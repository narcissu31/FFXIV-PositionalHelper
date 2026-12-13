using System;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace PositionalHelper;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 2;

    public bool Enabled { get; set; } = true;

    /// <summary>绿色提示区域的填充透明度。</summary>
    public float HintAlpha { get; set; } = 0.32f;

    /// <summary>分界线与外环透明度。</summary>
    public float LineAlpha { get; set; } = 0.75f;

    /// <summary>站到正确身位后绿色继续保留的秒数，之后淡出。</summary>
    public float CorrectHoldSeconds { get; set; } = 1.0f;

    public bool ShowLabel { get; set; } = true;

    public bool OnlyMelee { get; set; } = true;

    [NonSerialized]
    private IDalamudPluginInterface? _pluginInterface;

    public void Initialize(IDalamudPluginInterface pluginInterface) => _pluginInterface = pluginInterface;

    public void Save() => _pluginInterface?.SavePluginConfig(this);
}
