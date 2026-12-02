using System.Globalization;
using System.Text;

namespace Tf2HudIde.Core.Models3D;

public sealed record ModelVertex3D(
    float X, float Y, float Z,
    float Nx, float Ny, float Nz,
    float U, float V
);

public sealed record LoadedSourceModel(
    string ModelName,
    string SourceFilePath,
    IReadOnlyList<ModelVertex3D> Vertices,
    IReadOnlyList<int> TriangleIndices,
    IReadOnlyList<string> CdMaterials,
    IReadOnlyList<string> TextureNames,
    IReadOnlyList<string> ResolvedMaterialFiles,
    IReadOnlyList<string> MissingMaterialWarnings,
    string FormatSummary
);

/// <summary>
/// Pure .NET parser for Valve Source Engine models (.mdl + .vvd + .dx90.vtx) as well as text .obj / .smd meshes.
/// Enables real-time 3D viewport rendering and missing-texture validation inside the IDE.
/// </summary>
public static class SourceModelReader
{
    public static LoadedSourceModel? LoadModel(string filePath, string? projectOrModRoot = null)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        return ext switch
        {
            ".mdl" => LoadCompiledSourceMdl(filePath, projectOrModRoot),
            ".obj" => LoadWavefrontObj(filePath),
            ".smd" => LoadValveSmd(filePath),
            _ => null
        };
    }

    public static LoadedSourceModel LoadCompiledSourceMdl(string mdlPath, string? projectOrModRoot = null)
    {
        var mdlBytes = File.ReadAllBytes(mdlPath);
        string mdlName = Path.GetFileNameWithoutExtension(mdlPath);
        var textures = new List<string>();
        var cdMats = new List<string>();

        // Parse IDST header if valid
        if (mdlBytes.Length >= 224 && Encoding.ASCII.GetString(mdlBytes, 0, 4) == "IDST")
        {
            var rawName = Encoding.ASCII.GetString(mdlBytes, 12, 64).Split('\0')[0].Trim();
            if (!string.IsNullOrWhiteSpace(rawName))
                mdlName = rawName;

            int numTextures = BitConverter.ToInt32(mdlBytes, 204);
            int texOffset = BitConverter.ToInt32(mdlBytes, 208);
            int numCdTex = BitConverter.ToInt32(mdlBytes, 212);
            int cdTexOffset = BitConverter.ToInt32(mdlBytes, 216);

            // Each mstudiotexture_t is 64 bytes; first int32 is relative name offset from struct start
            if (numTextures > 0 && numTextures < 256 && texOffset > 0)
            {
                for (int i = 0; i < numTextures; i++)
                {
                    int entryPos = texOffset + i * 64;
                    if (entryPos + 4 > mdlBytes.Length) break;
                    int relNameOff = BitConverter.ToInt32(mdlBytes, entryPos);
                    int strPos = entryPos + relNameOff;
                    if (strPos > 0 && strPos < mdlBytes.Length)
                    {
                        var texName = ReadNullString(mdlBytes, strPos);
                        if (!string.IsNullOrWhiteSpace(texName))
                            textures.Add(texName.Replace('\\', '/'));
                    }
                }
            }

            if (numCdTex > 0 && numCdTex < 64 && cdTexOffset > 0)
            {
                for (int i = 0; i < numCdTex; i++)
                {
                    int offPos = cdTexOffset + i * 4;
                    if (offPos + 4 > mdlBytes.Length) break;
                    int strPos = BitConverter.ToInt32(mdlBytes, offPos);
                    if (strPos > 0 && strPos < mdlBytes.Length)
                    {
                        var cd = ReadNullString(mdlBytes, strPos).Replace('\\', '/').Trim('/');
                        if (!string.IsNullOrWhiteSpace(cd))
                            cdMats.Add(cd);
                    }
                }
            }
        }

        var dir = Path.GetDirectoryName(mdlPath) ?? string.Empty;
        var baseName = Path.GetFileNameWithoutExtension(mdlPath);
        var vvdPath = Path.Combine(dir, baseName + ".vvd");
        var vtxPath = File.Exists(Path.Combine(dir, baseName + ".dx90.vtx"))
            ? Path.Combine(dir, baseName + ".dx90.vtx")
            : Path.Combine(dir, baseName + ".vtx");

        List<ModelVertex3D> verts = [];
        List<int> indices = [];
        if (File.Exists(vvdPath))
            verts = ReadVvdLod0Vertices(File.ReadAllBytes(vvdPath));
        if (File.Exists(vtxPath) && verts.Count > 0)
            indices = ReadVtxLod0Triangles(File.ReadAllBytes(vtxPath), verts.Count);

        var (resolvedMats, missingMats) = ResolveMaterialFiles(
            projectOrModRoot ?? FindModRootFromModelPath(mdlPath),
            cdMats,
            textures);

        return new LoadedSourceModel(
            mdlName,
            mdlPath,
            verts,
            indices,
            cdMats,
            textures,
            resolvedMats,
            missingMats,
            $"Source MDL ({verts.Count} vértices, {indices.Count / 3} triángulos)");
    }

    public static List<ModelVertex3D> ReadVvdLod0Vertices(byte[] vvd)
    {
        if (vvd.Length < 64 || Encoding.ASCII.GetString(vvd, 0, 4) != "IDSV")
            return [];

        int version = BitConverter.ToInt32(vvd, 4);
        if (version != 4) return [];

        int numLod0Verts = BitConverter.ToInt32(vvd, 16);
        int numFixups = BitConverter.ToInt32(vvd, 48);
        int fixupStart = BitConverter.ToInt32(vvd, 52);
        int vertDataStart = BitConverter.ToInt32(vvd, 56);
        const int VertexStride = 48; // mstudiovertex_t = 16 boneweights + 12 pos + 12 normal + 8 uv

        if (vertDataStart < 64 || vertDataStart >= vvd.Length || numLod0Verts <= 0)
            return [];

        ModelVertex3D ReadOneVertex(int rawIndex)
        {
            int pos = vertDataStart + rawIndex * VertexStride;
            if (pos + VertexStride > vvd.Length)
                return new ModelVertex3D(0, 0, 0, 0, 1, 0, 0, 0);

            float x = BitConverter.ToSingle(vvd, pos + 16);
            float y = BitConverter.ToSingle(vvd, pos + 20);
            float z = BitConverter.ToSingle(vvd, pos + 24);
            float nx = BitConverter.ToSingle(vvd, pos + 28);
            float ny = BitConverter.ToSingle(vvd, pos + 32);
            float nz = BitConverter.ToSingle(vvd, pos + 36);
            float u = BitConverter.ToSingle(vvd, pos + 40);
            float v = BitConverter.ToSingle(vvd, pos + 44);
            // Convert Source Z-up (x right, y forward, z up) to WPF Y-up (x right, z up->Y, y forward->-Z)
            return new ModelVertex3D(x, z, -y, nx, nz, -ny, u, v);
        }

        var result = new List<ModelVertex3D>(Math.Min(numLod0Verts, 150000));
        if (numFixups > 0 && fixupStart > 0 && fixupStart + numFixups * 12 <= vvd.Length)
        {
            for (int f = 0; f < numFixups; f++)
            {
                int off = fixupStart + f * 12;
                int lod = BitConverter.ToInt32(vvd, off);
                int srcVertId = BitConverter.ToInt32(vvd, off + 4);
                int count = BitConverter.ToInt32(vvd, off + 8);
                if (lod >= 0 && count > 0)
                {
                    for (int k = 0; k < count && result.Count < numLod0Verts; k++)
                        result.Add(ReadOneVertex(srcVertId + k));
                }
            }
        }
        else
        {
            int maxAvailable = Math.Min(numLod0Verts, (vvd.Length - vertDataStart) / VertexStride);
            for (int i = 0; i < maxAvailable; i++)
                result.Add(ReadOneVertex(i));
        }

        return result;
    }

    public static List<int> ReadVtxLod0Triangles(byte[] vtx, int maxVertexCount)
    {
        // FileHeader_t (36 bytes): version(4), vertCacheSize(4), maxBonesStrip(2), maxBonesTri(2), maxBonesVert(4), checksum(4), numLODs(4), matTableOff(4), numBodyParts(4), bodyPartOffset(4)
        if (vtx.Length < 36) return [];
        int version = BitConverter.ToInt32(vtx, 0);
        if (version != 7) return [];

        int numBodyParts = BitConverter.ToInt32(vtx, 28);
        int bodyPartBase = BitConverter.ToInt32(vtx, 32);
        if (numBodyParts <= 0 || numBodyParts > 128 || bodyPartBase <= 0)
            return [];

        var triangles = new List<int>();
        int globalMeshVertexBase = 0;

        for (int bp = 0; bp < numBodyParts; bp++)
        {
            int bpPos = bodyPartBase + bp * 8;
            if (bpPos + 8 > vtx.Length) break;
            int numModels = BitConverter.ToInt32(vtx, bpPos);
            int modelOff = bpPos + BitConverter.ToInt32(vtx, bpPos + 4);

            for (int m = 0; m < numModels; m++)
            {
                int mPos = modelOff + m * 8;
                if (mPos + 8 > vtx.Length) break;
                int numLods = BitConverter.ToInt32(vtx, mPos);
                int lodOff = mPos + BitConverter.ToInt32(vtx, mPos + 4);
                if (numLods <= 0 || lodOff + 12 > vtx.Length) continue;

                // Read LOD 0 only (ModelLODHeader_t: numMeshes(4), meshOffset(4), switchPoint(4) = 12 bytes)
                int numMeshes = BitConverter.ToInt32(vtx, lodOff);
                int meshBase = lodOff + BitConverter.ToInt32(vtx, lodOff + 4);

                for (int me = 0; me < numMeshes; me++)
                {
                    // MeshHeader_t (packed): numStripGroups(4), stripGroupHeaderOffset(4), flags(1) = 9 bytes
                    int mePos = meshBase + me * 9;
                    if (mePos + 9 > vtx.Length) break;
                    int numStripGroups = BitConverter.ToInt32(vtx, mePos);
                    int sgBase = mePos + BitConverter.ToInt32(vtx, mePos + 4);

                    int meshVertStart = globalMeshVertexBase;
                    int meshMaxLocalVert = 0;

                    for (int sg = 0; sg < numStripGroups; sg++)
                    {
                        // StripGroupHeader_t (packed): numVerts(4), vertOff(4), numIndices(4), idxOff(4), numStrips(4), stripOff(4), flags(1) = 25 bytes
                        int sgPos = sgBase + sg * 25;
                        if (sgPos + 25 > vtx.Length) break;
                        int numVerts = BitConverter.ToInt32(vtx, sgPos);
                        int vertOff = sgPos + BitConverter.ToInt32(vtx, sgPos + 4);
                        int numIdx = BitConverter.ToInt32(vtx, sgPos + 8);
                        int idxOff = sgPos + BitConverter.ToInt32(vtx, sgPos + 12);
                        int numStrips = BitConverter.ToInt32(vtx, sgPos + 16);
                        int stripOff = sgPos + BitConverter.ToInt32(vtx, sgPos + 20);

                        if (numVerts <= 0 || numIdx < 3) continue;

                        for (int s = 0; s < numStrips; s++)
                        {
                            // StripHeader_t (packed): numIndices(4), indexOffset(4), numVerts(4), vertOffset(4), numBones(2), flags(1), numBoneStateChanges(4), boneStateChangeOffset(4) = 27 bytes
                            int stPos = stripOff + s * 27;
                            if (stPos + 27 > vtx.Length) break;
                            int stNumIdx = BitConverter.ToInt32(vtx, stPos);
                            int stIdxStart = BitConverter.ToInt32(vtx, stPos + 4);
                            byte stFlags = vtx[stPos + 18];
                            bool isStrip = (stFlags & 0x02) != 0;

                            int ReadMappedVertex(int idxIndex)
                            {
                                int rawIdxPos = idxOff + (stIdxStart + idxIndex) * 2;
                                if (rawIdxPos + 2 > vtx.Length) return -1;
                                ushort localVertIdx = BitConverter.ToUInt16(vtx, rawIdxPos);
                                if (localVertIdx >= numVerts) return -1;
                                // Vertex_t = 9 bytes, origMeshVertID at +4 (ushort)
                                int vPos = vertOff + localVertIdx * 9 + 4;
                                if (vPos + 2 > vtx.Length) return -1;
                                int origMeshVert = BitConverter.ToUInt16(vtx, vPos);
                                meshMaxLocalVert = Math.Max(meshMaxLocalVert, origMeshVert + 1);
                                int finalIdx = meshVertStart + origMeshVert;
                                return finalIdx >= 0 && finalIdx < maxVertexCount ? finalIdx : -1;
                            }

                            if (!isStrip)
                            {
                                for (int k = 0; k + 2 < stNumIdx; k += 3)
                                {
                                    int a = ReadMappedVertex(k);
                                    int b = ReadMappedVertex(k + 1);
                                    int c = ReadMappedVertex(k + 2);
                                    if (a >= 0 && b >= 0 && c >= 0)
                                    {
                                        triangles.Add(a);
                                        triangles.Add(b);
                                        triangles.Add(c);
                                    }
                                }
                            }
                            else
                            {
                                for (int k = 0; k + 2 < stNumIdx; k++)
                                {
                                    int a = ReadMappedVertex(k);
                                    int b = (k % 2 == 0) ? ReadMappedVertex(k + 1) : ReadMappedVertex(k + 2);
                                    int c = (k % 2 == 0) ? ReadMappedVertex(k + 2) : ReadMappedVertex(k + 1);
                                    if (a >= 0 && b >= 0 && c >= 0 && a != b && b != c && a != c)
                                    {
                                        triangles.Add(a);
                                        triangles.Add(b);
                                        triangles.Add(c);
                                    }
                                }
                            }
                        }
                    }

                    globalMeshVertexBase += meshMaxLocalVert;
                }
            }
        }

        return triangles;
    }

    public static LoadedSourceModel LoadWavefrontObj(string objPath)
    {
        var positions = new List<(float X, float Y, float Z)>();
        var uvs = new List<(float U, float V)>();
        var normals = new List<(float X, float Y, float Z)>();
        var verts = new List<ModelVertex3D>();
        var indices = new List<int>();
        var vertCache = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var rawLine in File.ReadLines(objPath))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (parts[0])
            {
                case "v" when parts.Length >= 4:
                    positions.Add((ParseF(parts[1]), ParseF(parts[2]), ParseF(parts[3])));
                    break;
                case "vt" when parts.Length >= 3:
                    uvs.Add((ParseF(parts[1]), 1f - ParseF(parts[2])));
                    break;
                case "vn" when parts.Length >= 4:
                    normals.Add((ParseF(parts[1]), ParseF(parts[2]), ParseF(parts[3])));
                    break;
                case "f" when parts.Length >= 4:
                    var faceIdx = new List<int>(parts.Length - 1);
                    for (int i = 1; i < parts.Length; i++)
                    {
                        if (!vertCache.TryGetValue(parts[i], out int idx))
                        {
                            var sub = parts[i].Split('/');
                            int pIdx = sub.Length > 0 && int.TryParse(sub[0], out var pi) ? ResolveObjIdx(pi, positions.Count) : 0;
                            int tIdx = sub.Length > 1 && int.TryParse(sub[1], out var ti) ? ResolveObjIdx(ti, uvs.Count) : -1;
                            int nIdx = sub.Length > 2 && int.TryParse(sub[2], out var ni) ? ResolveObjIdx(ni, normals.Count) : -1;
                            var p = pIdx >= 0 && pIdx < positions.Count ? positions[pIdx] : (0f, 0f, 0f);
                            var t = tIdx >= 0 && tIdx < uvs.Count ? uvs[tIdx] : (0f, 0f);
                            var n = nIdx >= 0 && nIdx < normals.Count ? normals[nIdx] : (0f, 1f, 0f);
                            idx = verts.Count;
                            verts.Add(new ModelVertex3D(p.Item1, p.Item2, p.Item3, n.Item1, n.Item2, n.Item3, t.Item1, t.Item2));
                            vertCache[parts[i]] = idx;
                        }
                        faceIdx.Add(idx);
                    }
                    for (int i = 1; i + 1 < faceIdx.Count; i++)
                    {
                        indices.Add(faceIdx[0]);
                        indices.Add(faceIdx[i]);
                        indices.Add(faceIdx[i + 1]);
                    }
                    break;
            }
        }

        return new LoadedSourceModel(
            Path.GetFileNameWithoutExtension(objPath),
            objPath,
            verts,
            indices,
            [],
            [],
            [],
            [],
            $"Wavefront OBJ ({verts.Count} vértices, {indices.Count / 3} triángulos)");
    }

    public static LoadedSourceModel LoadValveSmd(string smdPath)
    {
        var verts = new List<ModelVertex3D>();
        var indices = new List<int>();
        var mats = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool inTriangles = false;

        foreach (var rawLine in File.ReadLines(smdPath))
        {
            var line = rawLine.Trim();
            if (line.Equals("triangles", StringComparison.OrdinalIgnoreCase)) { inTriangles = true; continue; }
            if (line.Equals("end", StringComparison.OrdinalIgnoreCase)) { inTriangles = false; continue; }
            if (!inTriangles || string.IsNullOrEmpty(line)) continue;

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 9 && int.TryParse(parts[0], out _))
            {
                float x = ParseF(parts[1]), y = ParseF(parts[2]), z = ParseF(parts[3]);
                float nx = ParseF(parts[4]), ny = ParseF(parts[5]), nz = ParseF(parts[6]);
                float u = ParseF(parts[7]), v = 1f - ParseF(parts[8]);
                indices.Add(verts.Count);
                verts.Add(new ModelVertex3D(x, z, -y, nx, nz, -ny, u, v));
            }
            else if (parts.Length == 1)
            {
                mats.Add(parts[0]);
            }
        }

        return new LoadedSourceModel(
            Path.GetFileNameWithoutExtension(smdPath),
            smdPath,
            verts,
            indices,
            [],
            [.. mats],
            [],
            [],
            $"Valve SMD ({verts.Count} vértices, {indices.Count / 3} triángulos)");
    }

    private static (List<string> Resolved, List<string> Missing) ResolveMaterialFiles(
        string? modRoot,
        IReadOnlyList<string> cdMats,
        IReadOnlyList<string> textures)
    {
        var resolved = new List<string>();
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(modRoot) || !Directory.Exists(modRoot) || textures.Count == 0)
            return (resolved, missing);

        var matsDir = Path.Combine(modRoot, "materials");
        foreach (var tex in textures)
        {
            string cleanTex = tex.Replace('\\', '/').TrimStart('/');
            if (cleanTex.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase))
                cleanTex = cleanTex[..^4];

            string? foundVtf = null;
            foreach (var cd in cdMats.Count > 0 ? cdMats : [string.Empty])
            {
                var relBase = string.IsNullOrEmpty(cd) ? cleanTex : $"{cd.Trim('/')}/{cleanTex}";
                var candidateVtf = Path.Combine(matsDir, relBase.Replace('/', Path.DirectorySeparatorChar) + ".vtf");
                var candidateVmt = Path.Combine(matsDir, relBase.Replace('/', Path.DirectorySeparatorChar) + ".vmt");
                if (File.Exists(candidateVtf))
                {
                    foundVtf = candidateVtf;
                    break;
                }
                if (File.Exists(candidateVmt))
                {
                    foundVtf = candidateVmt;
                    break;
                }
            }

            if (foundVtf != null)
                resolved.Add(foundVtf);
            else
                missing.Add(cleanTex);
        }

        return (resolved, missing);
    }

    private static string? FindModRootFromModelPath(string mdlPath)
    {
        var cur = Directory.GetParent(mdlPath);
        while (cur != null)
        {
            if (Directory.Exists(Path.Combine(cur.FullName, "materials")))
                return cur.FullName;
            cur = cur.Parent;
        }
        return null;
    }

    private static string ReadNullString(byte[] data, int offset)
    {
        int end = offset;
        while (end < data.Length && data[end] != 0) end++;
        return Encoding.ASCII.GetString(data, offset, end - offset);
    }

    private static int ResolveObjIdx(int raw, int count) => raw > 0 ? raw - 1 : count + raw;

    private static float ParseF(string s) =>
        float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float val) ? val : 0f;
}
