using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace PositionalHelper;

internal sealed class PluginUi : IDisposable
{
    private readonly Configuration _config;

    public PluginUi(Configuration config) => _config = config;

    public bool Visible { get; set; }

    public void Draw()
    {
        if (!Visible)
        {
            return;
        }

        var open = Visible;
        ImGui.SetNextWindowSize(new Vector2(340f, 275f), ImGuiCond.FirstUseEver);

        if (ImGui.Begin("身位提示 / Positional Helper", ref open))
        {
            var enabled = _config.Enabled;
            if (ImGui.Checkbox("启用", ref enabled))
            {
                _config.Enabled = enabled;
                _config.Save();
            }

            ImGui.Separator();

            var radius = _config.Radius;
            if (ImGui.SliderFloat("显示半径 (码)", ref radius, 1.5f, 8f, "%.1f"))
            {
                _config.Radius = radius;
                _config.Save();
            }

            var alpha = _config.FillAlpha;
            if (ImGui.SliderFloat("填充不透明度", ref alpha, 0.02f, 0.6f, "%.2f"))
            {
                _config.FillAlpha = alpha;
                _config.Save();
            }

            var showLabel = _config.ShowLabel;
            if (ImGui.Checkbox("显示区域文字", ref showLabel))
            {
                _config.ShowLabel = showLabel;
                _config.Save();
            }

            var showDivider = _config.ShowDivider;
            if (ImGui.Checkbox("显示分界线", ref showDivider))
            {
                _config.ShowDivider = showDivider;
                _config.Save();
            }

            var onlyMelee = _config.OnlyMelee;
            if (ImGui.Checkbox("仅在带身位的近战职业显示", ref onlyMelee))
            {
                _config.OnlyMelee = onlyMelee;
                _config.Save();
            }

            ImGui.Separator();
            ImGui.TextDisabled("侧面 = 青   背面 = 橙   正面 = 灰（无需身位）");
            ImGui.TextDisabled("当前区域会高亮。/posh 打开此窗口。");
        }

        ImGui.End();
        Visible = open;
    }

    public void Dispose() => _config.Save();
}
