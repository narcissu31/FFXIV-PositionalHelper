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
        ImGui.SetNextWindowSize(new Vector2(340f, 350f), ImGuiCond.FirstUseEver);

        if (ImGui.Begin("身位提示 / Positional Helper", ref open))
        {
            var enabled = _config.Enabled;
            if (ImGui.Checkbox("启用", ref enabled))
            {
                _config.Enabled = enabled;
                _config.Save();
            }

            ImGui.Separator();

            var hintAlpha = _config.HintAlpha;
            if (ImGui.SliderFloat("绿色提示不透明度", ref hintAlpha, 0.05f, 0.8f, "%.2f"))
            {
                _config.HintAlpha = hintAlpha;
                _config.Save();
            }

            var lineAlpha = _config.LineAlpha;
            if (ImGui.SliderFloat("分界线不透明度", ref lineAlpha, 0.1f, 1f, "%.2f"))
            {
                _config.LineAlpha = lineAlpha;
                _config.Save();
            }

            var radiusScale = _config.RadiusScale;
            if (ImGui.SliderFloat("半径系数", ref radiusScale, 0.5f, 1.5f, "%.2f"))
            {
                _config.RadiusScale = radiusScale;
                _config.Save();
            }

            var thickness = _config.LineThickness;
            if (ImGui.SliderFloat("线条粗细", ref thickness, 0.5f, 4f, "%.1f"))
            {
                _config.LineThickness = thickness;
                _config.Save();
            }

            var heightOffset = _config.HeightOffset;
            if (ImGui.SliderFloat("垂直校准 (码)", ref heightOffset, -6f, 1f, "%.2f"))
            {
                _config.HeightOffset = heightOffset;
                _config.Save();
            }

            var useCenter = _config.UseModelCenter;
            if (ImGui.Checkbox("锚点用模型中心（推荐）", ref useCenter))
            {
                _config.UseModelCenter = useCenter;
                _config.Save();
            }

            var hold = _config.CorrectHoldSeconds;
            if (ImGui.SliderFloat("站对后保留 (秒)", ref hold, 0f, 3f, "%.1f"))
            {
                _config.CorrectHoldSeconds = hold;
                _config.Save();
            }

            var showLabel = _config.ShowLabel;
            if (ImGui.Checkbox("站错时显示文字提示", ref showLabel))
            {
                _config.ShowLabel = showLabel;
                _config.Save();
            }

            var onlyMelee = _config.OnlyMelee;
            if (ImGui.Checkbox("仅在带身位的近战职业显示", ref onlyMelee))
            {
                _config.OnlyMelee = onlyMelee;
                _config.Save();
            }

            ImGui.Separator();
            ImGui.TextDisabled("提前 2 个 GCD 亮绿：按绿色那块站位即可");
            ImGui.TextDisabled("Alt+Q 快速开关；/posh 打开此窗口");
        }

        ImGui.End();
        Visible = open;
    }

    public void Dispose() => _config.Save();
}
