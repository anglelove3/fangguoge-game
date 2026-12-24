using Godot;

/// <summary>
/// 语音条 / 结局独白的可选实录查找。
/// 有文件就播，没有就安静跳过——Module 4 的波形和字幕继续工作。
///
/// 约定路径（把录音丢进去即可，不必改代码）：
///   res://assets/audio/voice/{key}.ogg
///   res://assets/audio/voice/{key}.wav
///   res://assets/audio/voice/{key}.mp3
/// 微信：key = "{chatId}_voice" 或消息自带 Audio 字段。
/// 结局独白：key = "ending_{sunny|south|hermit|hidden}_open"。
/// </summary>
public static class VoiceClip
{
    public static readonly string[] Extensions = { ".ogg", ".wav", ".mp3" };

    public static string Resolve(string explicitPath, string fallbackKey)
    {
        if (!string.IsNullOrEmpty(explicitPath) && ResourceLoader.Exists(explicitPath))
            return explicitPath;
        if (string.IsNullOrEmpty(fallbackKey))
            return "";
        foreach (var ext in Extensions)
        {
            string path = $"res://assets/audio/voice/{fallbackKey}{ext}";
            if (ResourceLoader.Exists(path))
                return path;
        }
        return "";
    }

    public static bool TryPlay(AudioStreamPlayer player, string explicitPath, string fallbackKey)
    {
        if (player == null)
            return false;
        string path = Resolve(explicitPath, fallbackKey);
        if (string.IsNullOrEmpty(path))
            return false;
        player.Stream = GD.Load<AudioStream>(path);
        player.Play();
        return true;
    }
}
