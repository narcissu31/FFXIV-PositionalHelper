using System;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace PositionalHelper;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 3;

    public bool Enabled { get; set; } = true;

    /// <summary>提示文字字号。</summary>
    public float FontSize { get; set; } = 40f;

    /// <summary>站到正确身位后文字继续保留的秒数，之后淡出。</summary>
    public float CorrectHoldSeconds { get; set; } = 1.0f;

    public bool OnlyMelee { get; set; } = true;

    [NonSerialized]
    private IDalamudPluginInterface? _pluginInterface;

    public void Initialize(IDalamudPluginInterface pluginInterface) => _pluginInterface = pluginInterface;

    public void Save() => _pluginInterface?.SavePluginConfig(this);
}
