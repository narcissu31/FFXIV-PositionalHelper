using System;
using Dalamud.Configuration;
using Dalamud.Plugin;

namespace PositionalHelper;

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public bool Enabled { get; set; } = true;

    public float Radius { get; set; } = 3.0f;

    public float FillAlpha { get; set; } = 0.25f;

    public bool ShowLabel { get; set; } = true;

    public bool ShowDivider { get; set; } = true;

    public bool OnlyMelee { get; set; } = true;

    public bool OnlyInCombat { get; set; }

    [NonSerialized]
    private IDalamudPluginInterface? _pluginInterface;

    public void Initialize(IDalamudPluginInterface pluginInterface) => _pluginInterface = pluginInterface;

    public void Save() => _pluginInterface?.SavePluginConfig(this);
}
