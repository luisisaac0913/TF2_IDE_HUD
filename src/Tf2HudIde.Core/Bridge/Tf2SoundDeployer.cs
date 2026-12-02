using System.Text;

namespace Tf2HudIde.Core.Bridge;

public enum Tf2SoundSlot
{
    Hitsound,
    Killsound
}

public sealed record WavValidationResult(
    bool IsValidWav,
    bool IsTf2Safe,
    int SampleRate,
    int BitsPerSample,
    int Channels,
    double DurationSeconds,
    string Summary
);

/// <summary>
/// Validates WAV PCM audio headers and deploys hitsound / killsound files to <c>sound/ui/</c>.
/// </summary>
public static class Tf2SoundDeployer
{
    public static string GetSlotRelativePath(Tf2SoundSlot slot) => slot switch
    {
        Tf2SoundSlot.Killsound => "sound/ui/killsound.wav",
        _ => "sound/ui/hitsound.wav"
    };

    public static string GetSlotAbsolutePath(string projectRoot, Tf2SoundSlot slot) =>
        Path.Combine(projectRoot, GetSlotRelativePath(slot).Replace('/', Path.DirectorySeparatorChar));

    public static WavValidationResult ValidateWavFile(string wavPath)
    {
        if (!File.Exists(wavPath))
            return new WavValidationResult(false, false, 0, 0, 0, 0, "Archivo no encontrado.");

        try
        {
            var bytes = File.ReadAllBytes(wavPath);
            return ValidateWavBytes(bytes);
        }
        catch (Exception ex)
        {
            return new WavValidationResult(false, false, 0, 0, 0, 0, $"Error leyendo WAV: {ex.Message}");
        }
    }

    public static WavValidationResult ValidateWavBytes(byte[] bytes)
    {
        if (bytes.Length < 44)
            return new WavValidationResult(false, false, 0, 0, 0, 0, "Archivo demasiado pequeño para ser WAV válido.");

        if (Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF" ||
            Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE")
        {
            return new WavValidationResult(false, false, 0, 0, 0, 0, "El archivo no tiene cabecera RIFF/WAVE válida.");
        }

        int pos = 12;
        int audioFormat = 0;
        int channels = 0;
        int sampleRate = 0;
        int byteRate = 0;
        int bitsPerSample = 0;
        int dataSize = 0;
        bool foundFmt = false;

        while (pos + 8 <= bytes.Length)
        {
            var chunkId = Encoding.ASCII.GetString(bytes, pos, 4);
            int chunkSize = BitConverter.ToInt32(bytes, pos + 4);
            if (chunkSize < 0) break;

            int payloadPos = pos + 8;
            if (chunkId == "fmt " && payloadPos + 16 <= bytes.Length)
            {
                audioFormat = BitConverter.ToUInt16(bytes, payloadPos);
                channels = BitConverter.ToUInt16(bytes, payloadPos + 2);
                sampleRate = BitConverter.ToInt32(bytes, payloadPos + 4);
                byteRate = BitConverter.ToInt32(bytes, payloadPos + 8);
                bitsPerSample = BitConverter.ToUInt16(bytes, payloadPos + 14);
                foundFmt = true;
            }
            else if (chunkId == "data")
            {
                dataSize = Math.Min(chunkSize, Math.Max(0, bytes.Length - payloadPos));
            }

            long nextPos = (long)payloadPos + chunkSize + (chunkSize & 1);
            if (nextPos > int.MaxValue || nextPos <= pos) break;
            pos = (int)nextPos;
        }

        if (!foundFmt)
            return new WavValidationResult(false, false, 0, 0, 0, 0, "No se encontró el bloque 'fmt ' en el WAV.");

        double duration = byteRate > 0 ? Math.Round((double)dataSize / byteRate, 2) : 0;
        bool isPcm = audioFormat == 1;
        bool goodRate = sampleRate is 11025 or 22050 or 44100;
        bool goodBits = bitsPerSample == 16;
        bool isSafe = isPcm && goodBits && goodRate;

        string summary = isSafe
            ? $"WAV listo para TF2 · PCM {bitsPerSample}-bit · {sampleRate} Hz · {(channels == 1 ? "Mono" : "Estéreo")} ({duration:0.00}s)"
            : !isPcm
                ? $"Formato WAV {audioFormat} no PCM (TF2 requiere PCM sin compresión 16-bit / <=44100 Hz)."
                : $"Advertencia TF2: {bitsPerSample}-bit @ {sampleRate} Hz (TF2 funciona mejor en PCM 16-bit 44100 Hz).";

        return new WavValidationResult(true, isSafe, sampleRate, bitsPerSample, channels, duration, summary);
    }

    public static (bool Success, string Message, WavValidationResult Validation) InstallSound(
        string projectRoot,
        string sourceWavPath,
        Tf2SoundSlot slot)
    {
        var val = ValidateWavFile(sourceWavPath);
        if (!val.IsValidWav)
            return (false, val.Summary, val);

        var dest = GetSlotAbsolutePath(projectRoot, slot);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.Copy(sourceWavPath, dest, overwrite: true);

        return (true, $"{GetSlotRelativePath(slot)} instalado ({val.Summary})", val);
    }

    public static bool RemoveSound(string projectRoot, Tf2SoundSlot slot)
    {
        var dest = GetSlotAbsolutePath(projectRoot, slot);
        if (!File.Exists(dest)) return false;
        File.Delete(dest);
        return true;
    }
}
