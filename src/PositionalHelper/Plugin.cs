using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace PositionalHelper;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/posh";

    public static string Name => "Positional Helper";

    [PluginService]
    internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    [PluginService]
    internal static IObjectTable ObjectTable { get; private set; } = null!;

    [PluginService]
    internal static ITargetManager TargetManager { get; private set; } = null!;

    [PluginService]
    internal static IGameGui GameGui { get; private set; } = null!;

    [PluginService]
    internal static ICommandManager CommandManager { get; private set; } = null!;

    [PluginService]
    internal static IPluginLog Log { get; private set; } = null!;

    private readonly Configuration _config;
    private readonly PluginUi _ui;

    public Plugin()
    {
        _config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        _config.Initialize(PluginInterface);

        _ui = new PluginUi(_config);

        PluginInterface.UiBuilder.Draw += Draw;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfig;
        PluginInterface.UiBuilder.OpenMainUi += ToggleConfig;

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "打开/关闭身位提示设置窗口",
        });

        Log.Information("[PositionalHelper] loaded");
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfig;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleConfig;
        CommandManager.RemoveHandler(CommandName);
        _ui.Dispose();
    }

    private void ToggleConfig() => _ui.Visible = !_ui.Visible;

    private void OnCommand(string command, string args) => _ui.Visible = true;

    private void Draw()
    {
        _ui.Draw();

        if (!_config.Enabled)
        {
            return;
        }

        if (ObjectTable.LocalPlayer is not { } player)
        {
            return;
        }

        if (TargetManager.Target is not { } target)
        {
            return;
        }

        if (!target.IsTargetable || target.ObjectKind != ObjectKind.BattleNpc)
        {
            return;
        }

        if (_config.OnlyMelee && !PositionalGeometry.HasPositionals(player.ClassJob.RowId))
        {
            return;
        }

        var targetPosition = target.Position;
        var distance = Vector3.Distance(player.Position, targetPosition);
        if (distance > 30f)
        {
            return;
        }

        if (!GameGui.WorldToScreen(targetPosition, out var centerScreen))
        {
            return;
        }

        var rotation = target.Rotation;
        var radius = target.HitboxRadius + MathF.Max(1.5f, _config.Radius);
        var zone = PositionalGeometry.Classify(
            PositionalGeometry.RelativeAngle(targetPosition, rotation, player.Position));

        var alpha = Math.Clamp(_config.FillAlpha, 0.02f, 0.9f);
        var drawList = ImGui.GetBackgroundDrawList();

        var frontColor = Rgba(190, 190, 190, zone == PositionalZone.Front ? alpha * 2.6f : alpha * 0.45f);
        var flankColor = Rgba(80, 200, 230, zone is PositionalZone.FlankLeft or PositionalZone.FlankRight ? alpha * 2.6f : alpha);
        var rearColor = Rgba(245, 170, 70, zone == PositionalZone.Rear ? alpha * 2.6f : alpha);

        const float quarter = MathF.PI / 4f;
        const float half = MathF.PI / 2f;

        FillSector(drawList, targetPosition, centerScreen, rotation - quarter - half, half, radius, frontColor);
        FillSector(drawList, targetPosition, centerScreen, rotation + quarter, half, radius, flankColor);
        FillSector(drawList, targetPosition, centerScreen, rotation + quarter + half, half, radius, rearColor);
        FillSector(drawList, targetPosition, centerScreen, rotation - quarter - half - half, half, radius, flankColor);

        if (_config.ShowDivider)
        {
            DrawDivider(drawList, targetPosition, centerScreen, rotation - quarter, radius, 0x80FFFFFF);
            DrawDivider(drawList, targetPosition, centerScreen, rotation + quarter, radius, 0x80FFFFFF);
            DrawDivider(drawList, targetPosition, centerScreen, rotation + quarter + half, radius, 0x80FFFFFF);
            DrawDivider(drawList, targetPosition, centerScreen, rotation - quarter - half, radius, 0x80FFFFFF);
        }

        if (_config.ShowLabel)
        {
            DrawZoneLabel(drawList, centerScreen, zone);
        }
    }

    private void FillSector(
        ImDrawListPtr drawList,
        Vector3 worldCenter,
        Vector2 screenCenter,
        float startAngle,
        float sweep,
        float radius,
        uint color)
    {
        const int segments = 12;
        Vector2? previous = null;

        for (var i = 0; i <= segments; i++)
        {
            var angle = startAngle + sweep * i / segments;
            var world = worldCenter + new Vector3(MathF.Sin(angle) * radius, 0f, MathF.Cos(angle) * radius);

            if (!GameGui.WorldToScreen(world, out var screen))
            {
                previous = null;
                continue;
            }

            if (previous.HasValue)
            {
                drawList.AddTriangleFilled(screenCenter, previous.Value, screen, color);
            }

            previous = screen;
        }
    }

    private void DrawDivider(
        ImDrawListPtr drawList,
        Vector3 worldCenter,
        Vector2 screenCenter,
        float angle,
        float radius,
        uint color)
    {
        var world = worldCenter + new Vector3(MathF.Sin(angle) * radius, 0f, MathF.Cos(angle) * radius);
        if (GameGui.WorldToScreen(world, out var screen))
        {
            drawList.AddLine(screenCenter, screen, color, 1.5f);
        }
    }

    private static void DrawZoneLabel(ImDrawListPtr drawList, Vector2 centerScreen, PositionalZone zone)
    {
        var text = PositionalGeometry.ZoneName(zone);
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var size = ImGui.CalcTextSize(text);
        var position = centerScreen + new Vector2(-size.X / 2f, -48f);
        var color = zone switch
        {
            PositionalZone.Front => Rgba(230, 230, 230, 1f),
            PositionalZone.Rear => Rgba(255, 200, 110, 1f),
            _ => Rgba(120, 225, 255, 1f),
        };

        drawList.AddText(position + new Vector2(1f, 1f), 0xCC000000, text);
        drawList.AddText(position, color, text);
    }

    private static uint Rgba(byte r, byte g, byte b, float alpha)
    {
        var a = (uint)(Math.Clamp(alpha, 0f, 1f) * 255f);
        return (a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;
    }
}
