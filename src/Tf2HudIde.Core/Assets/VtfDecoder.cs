using System.Text;

namespace Tf2HudIde.Core.Assets;

public sealed record VtfImage(int Width, int Height, int Format, byte[] Bgra32Pixels);

public static class VtfDecoder
{
    public static VtfImage? DecodeFile(string path)
    {
        if (!File.Exists(path)) return null;
        return Decode(File.ReadAllBytes(path));
    }

    public static VtfImage? Decode(byte[] data)
    {
        if (data.Length < 64) return null;
        if (Encoding.ASCII.GetString(data, 0, 4) != "VTF\0") return null;

        uint verMaj = BitConverter.ToUInt32(data, 4);
        uint verMin = BitConverter.ToUInt32(data, 8);
        int headerSize = (int)BitConverter.ToUInt32(data, 12);
        int width = BitConverter.ToUInt16(data, 16);
        int height = BitConverter.ToUInt16(data, 18);
        int frames = Math.Max(1, (int)BitConverter.ToUInt16(data, 24));
        int format = BitConverter.ToInt32(data, 52);
        int mipCount = Math.Max(1, (int)data[56]);

        if (width <= 0 || height <= 0 || width > 4096 || height > 4096)
            return null;

        int mip0Size = ComputeImageByteSize(width, height, format);
        if (mip0Size <= 0) return null;

        // Calculate mip0 offset cleanly:
        // In v7.3+, check resource entry for high-res image data (tag 0x30, 0x00, 0x00)
        int highResStart = headerSize;
        if (verMaj == 7 && verMin >= 3 && data.Length >= 80)
        {
            uint numRes = BitConverter.ToUInt32(data, 76);
            int tableOffset = 80;
            for (int i = 0; i < numRes && tableOffset + 8 <= data.Length; i++)
            {
                if (data[tableOffset] == 0x30 && data[tableOffset + 1] == 0x00 && data[tableOffset + 2] == 0x00)
                {
                    highResStart = (int)BitConverter.ToUInt32(data, tableOffset + 4);
                    break;
                }
                tableOffset += 8;
            }
        }

        // Compute total high-res mipmap chain for frame 0 (mipmaps stored smallest -> largest)
        int totalFrameBytes = 0;
        for (int m = mipCount - 1; m >= 0; m--)
        {
            int mw = Math.Max(1, width >> m);
            int mh = Math.Max(1, height >> m);
            totalFrameBytes += ComputeImageByteSize(mw, mh, format);
        }

        // For standard single-frame or multi-frame VTF, frame 0 mip0 sits at the end of frame 0's mipmap chain
        // or at data.Length - mip0Size for single-frame v7.0-7.2 files.
        int mip0Offset = highResStart + totalFrameBytes - mip0Size;
        if (mip0Offset < 0 || mip0Offset + mip0Size > data.Length)
        {
            // Fallback: last mip0Size bytes if single frame
            if (frames == 1 && data.Length >= mip0Size)
                mip0Offset = data.Length - mip0Size;
            else
                return null;
        }

        var pixels = DecodeFormat(data, mip0Offset, width, height, format);
        return pixels == null ? null : new VtfImage(width, height, format, pixels);
    }

    private static int ComputeImageByteSize(int w, int h, int format) => format switch
    {
        0 or 1 or 12 => w * h * 4, // RGBA8888, ABGR8888, BGRA8888
        2 or 3 => w * h * 3,       // RGB888, BGR888
        13 => Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * 8,   // DXT1
        14 or 15 => Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * 16, // DXT3, DXT5
        _ => 0
    };

    private static byte[]? DecodeFormat(byte[] src, int offset, int w, int h, int format)
    {
        var dst = new byte[w * h * 4];
        switch (format)
        {
            case 0: // RGBA8888 -> BGRA32
                for (int i = 0; i < w * h; i++)
                {
                    int s = offset + i * 4;
                    int d = i * 4;
                    dst[d] = src[s + 2];
                    dst[d + 1] = src[s + 1];
                    dst[d + 2] = src[s];
                    dst[d + 3] = src[s + 3];
                }
                return dst;

            case 1: // ABGR8888 -> BGRA32
                for (int i = 0; i < w * h; i++)
                {
                    int s = offset + i * 4;
                    int d = i * 4;
                    dst[d] = src[s + 1];
                    dst[d + 1] = src[s + 2];
                    dst[d + 2] = src[s + 3];
                    dst[d + 3] = src[s];
                }
                return dst;

            case 2: // RGB888 -> BGRA32
                for (int i = 0; i < w * h; i++)
                {
                    int s = offset + i * 3;
                    int d = i * 4;
                    dst[d] = src[s + 2];
                    dst[d + 1] = src[s + 1];
                    dst[d + 2] = src[s];
                    dst[d + 3] = 255;
                }
                return dst;

            case 3: // BGR888 -> BGRA32
                for (int i = 0; i < w * h; i++)
                {
                    int s = offset + i * 3;
                    int d = i * 4;
                    dst[d] = src[s];
                    dst[d + 1] = src[s + 1];
                    dst[d + 2] = src[s + 2];
                    dst[d + 3] = 255;
                }
                return dst;

            case 12: // BGRA8888
                Buffer.BlockCopy(src, offset, dst, 0, w * h * 4);
                return dst;

            case 13: // DXT1
                DecodeDxt(src, offset, w, h, dst, mode: 1);
                return dst;

            case 14: // DXT3
                DecodeDxt(src, offset, w, h, dst, mode: 3);
                return dst;

            case 15: // DXT5
                DecodeDxt(src, offset, w, h, dst, mode: 5);
                return dst;

            default:
                return null;
        }
    }

    private static void DecodeDxt(byte[] src, int offset, int w, int h, byte[] dst, int mode)
    {
        int bw = Math.Max(1, (w + 3) / 4);
        int bh = Math.Max(1, (h + 3) / 4);
        int pos = offset;

        Span<byte> r = stackalloc byte[4];
        Span<byte> g = stackalloc byte[4];
        Span<byte> b = stackalloc byte[4];
        Span<byte> a = stackalloc byte[4];
        Span<byte> alphas5 = stackalloc byte[8];

        for (int by = 0; by < bh; by++)
        {
            for (int bx = 0; bx < bw; bx++)
            {
                int alphaOffset = pos;
                int colorOffset = mode == 1 ? pos : pos + 8;
                pos += mode == 1 ? 8 : 16;

                ushort c0 = BitConverter.ToUInt16(src, colorOffset);
                ushort c1 = BitConverter.ToUInt16(src, colorOffset + 2);
                uint colorIndices = BitConverter.ToUInt32(src, colorOffset + 4);

                UnpackRgb565(c0, out r[0], out g[0], out b[0]);
                UnpackRgb565(c1, out r[1], out g[1], out b[1]);
                a[0] = a[1] = a[2] = 255;
                a[3] = 255;

                if (mode == 1 && c0 <= c1)
                {
                    r[2] = (byte)((r[0] + r[1]) / 2);
                    g[2] = (byte)((g[0] + g[1]) / 2);
                    b[2] = (byte)((b[0] + b[1]) / 2);
                    r[3] = g[3] = b[3] = 0;
                    a[3] = 0;
                }
                else
                {
                    r[2] = (byte)((2 * r[0] + r[1]) / 3);
                    g[2] = (byte)((2 * g[0] + g[1]) / 3);
                    b[2] = (byte)((2 * b[0] + b[1]) / 3);
                    r[3] = (byte)((r[0] + 2 * r[1]) / 3);
                    g[3] = (byte)((g[0] + 2 * g[1]) / 3);
                    b[3] = (byte)((b[0] + 2 * b[1]) / 3);
                }

                ulong alphaBits5 = 0;
                if (mode == 5)
                {
                    byte a0 = src[alphaOffset];
                    byte a1 = src[alphaOffset + 1];
                    alphas5[0] = a0;
                    alphas5[1] = a1;
                    if (a0 > a1)
                    {
                        for (int k = 1; k <= 6; k++)
                            alphas5[k + 1] = (byte)(((7 - k) * a0 + k * a1) / 7);
                    }
                    else
                    {
                        for (int k = 1; k <= 4; k++)
                            alphas5[k + 1] = (byte)(((5 - k) * a0 + k * a1) / 5);
                        alphas5[6] = 0;
                        alphas5[7] = 255;
                    }

                    for (int k = 0; k < 6; k++)
                        alphaBits5 |= (ulong)src[alphaOffset + 2 + k] << (8 * k);
                }

                for (int py = 0; py < 4; py++)
                {
                    int y = by * 4 + py;
                    if (y >= h) continue;
                    for (int px = 0; px < 4; px++)
                    {
                        int x = bx * 4 + px;
                        if (x >= w) continue;

                        int idx = py * 4 + px;
                        int ci = (int)((colorIndices >> (idx * 2)) & 0x3);
                        byte alpha = a[ci];

                        if (mode == 3)
                        {
                            byte raw4 = src[alphaOffset + idx / 2];
                            int nib = (idx % 2 == 0) ? (raw4 & 0xF) : (raw4 >> 4);
                            alpha = (byte)(nib * 17);
                        }
                        else if (mode == 5)
                        {
                            int ai = (int)((alphaBits5 >> (idx * 3)) & 0x7);
                            alpha = alphas5[ai];
                        }

                        int dstIdx = (y * w + x) * 4;
                        dst[dstIdx] = b[ci];
                        dst[dstIdx + 1] = g[ci];
                        dst[dstIdx + 2] = r[ci];
                        dst[dstIdx + 3] = alpha;
                    }
                }
            }
        }
    }

    private static void UnpackRgb565(ushort c, out byte r, out byte g, out byte b)
    {
        int r5 = (c >> 11) & 0x1F;
        int g6 = (c >> 5) & 0x3F;
        int b5 = c & 0x1F;
        r = (byte)((r5 << 3) | (r5 >> 2));
        g = (byte)((g6 << 2) | (g6 >> 4));
        b = (byte)((b5 << 3) | (b5 >> 2));
    }
}
