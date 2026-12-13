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
        ImGui.SetNextWindowSize(new Vector2(340f, 210f), ImGuiCond.FirstUseEver);

        if (ImGui.Begin("身位提示 / Positional Helper", ref open))
        {
            var enabled = _config.Enabled;
            if (ImGui.Checkbox("启用", ref enabled))
            {
                _config.Enabled = enabled;
                _config.Save();
            }

            ImGui.Separator();

            var fontSize = _config.FontSize;
            if (ImGui.SliderFloat("文字字号", ref fontSize, 16f, 80f, "%.0f"))
            {
                _config.FontSize = fontSize;
                _config.Save();
            }

            var hold = _config.CorrectHoldSeconds;
            if (ImGui.SliderFloat("站对后保留 (秒)", ref hold, 0f, 3f, "%.1f"))
            {
                _config.CorrectHoldSeconds = hold;
                _config.Save();
            }

            var onlyMelee = _config.OnlyMelee;
            if (ImGui.Checkbox("仅在带身位的近战职业显示", ref onlyMelee))
            {
                _config.OnlyMelee = onlyMelee;
                _config.Save();
            }

            ImGui.Separator();
            ImGui.TextDisabled("绿色 = 还有 2 个 GCD；黄色 = 只剩 1 个 GCD");
            ImGui.TextDisabled("站对后文字保留设定秒数再淡出");
            ImGui.TextDisabled("Alt+Q 快速开关；/posh 打开此窗口");
        }

        ImGui.End();
        Visible = open;
    }

    public void Dispose() => _config.Save();
}
