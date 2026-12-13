using System;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace PositionalHelper;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 4;

    public bool Enabled { get; set; } = true;

    /// <summary>提示文字字号（矢量重建字体图集，不是位图拉伸）。</summary>
    public float FontSize { get; set; } = 80f;

    /// <summary>文字不透明度百分比，20 ~ 100。</summary>
    public float TextOpacity { get; set; } = 100f;

    /// <summary>语音音量，0 ~ 100。</summary>
    public float Volume { get; set; } = 80f;

    /// <summary>是否播报语音。</summary>
    public bool VoiceEnabled { get; set; } = true;

    /// <summary>站到正确身位后文字继续保留的秒数，之后淡出。</summary>
    public float CorrectHoldSeconds { get; set; } = 1.0f;

    public bool OnlyMelee { get; set; } = true;

    [NonSerialized]
    private IDalamudPluginInterface? _pluginInterface;

    public void Initialize(IDalamudPluginInterface pluginInterface) => _pluginInterface = pluginInterface;

    public void Save() => _pluginInterface?.SavePluginConfig(this);
}
