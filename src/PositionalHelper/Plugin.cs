using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace PositionalHelper;

public sealed class Plugin : IDalamudPlugin
{
    private const string CommandName = "/posh";

    // 蝰蛇基础连击链的技能 ID（取自实战日志里的 ACR 提交记录）。
    private const uint HuntersSting = 34608u;
    private const uint SwiftskinsSting = 34609u;
    private const uint FlankstingStrike = 34610u;
    private const uint FlanksbaneFang = 34611u;
    private const uint HindstingStrike = 34612u;
    private const uint HindsbaneFang = 34613u;

    /// <summary>站对后绿色淡出时长（秒）。</summary>
    private const float FadeSeconds = 0.45f;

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
    internal static IKeyState KeyState { get; private set; } = null!;

    [PluginService]
    internal static IPluginLog Log { get; private set; } = null!;

    private readonly Configuration _config;
    private readonly PluginUi _ui;

    private DateTime? _satisfiedSince;
    private bool _hotkeyWasDown;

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

        Log.Information("[PositionalHelper] loaded v1.2.0");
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
        PollHotkey();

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
        if (Vector3.Distance(player.Position, targetPosition) > 30f)
        {
            return;
        }

        // 锚点：优先取模型中心（与游戏渲染目标圈的口径一致），失败时回退到 Position。
        var anchor = targetPosition;
        if (_config.UseModelCenter && TryGetModelCenter(target, out var modelCenter))
        {
            anchor = new Vector3(modelCenter.X, targetPosition.Y, modelCenter.Z);
        }

        // 半径取目标圈（hitbox）并按系数微调。
        var radius = target.HitboxRadius * Math.Clamp(_config.RadiusScale, 0.3f, 2.0f);
        if (radius < 0.1f)
        {
            return;
        }

        var groundCenter = anchor;
        groundCenter.Y += _config.HeightOffset;

        if (!GameGui.WorldToScreen(groundCenter, out var centerScreen, out var centerInView) || !centerInView)
        {
            return;
        }

        var thickness = Math.Clamp(_config.LineThickness, 0.5f, 4f);
        var rotation = target.Rotation;
        var zone = PositionalGeometry.Classify(
            PositionalGeometry.RelativeAngle(anchor, rotation, player.Position));

        var requirement = RequirementFromCombo(ReadComboNextAction());
        var satisfied = PositionalGeometry.Satisfies(zone, requirement);
        var hintAlpha = EvaluateHintAlpha(requirement, satisfied);

        var drawList = ImGui.GetBackgroundDrawList();
        const float quarter = MathF.PI / 4f;
        const float half = MathF.PI / 2f;

        if (hintAlpha > 0.002f)
        {
            var green = Rgba(70, 220, 120, hintAlpha);
            if (requirement == PositionalRequirement.Flank)
            {
                FillSector(drawList, groundCenter, centerScreen, rotation + quarter, half, radius, green);
                FillSector(drawList, groundCenter, centerScreen, rotation - quarter - half, half, radius, green);
            }
            else if (requirement == PositionalRequirement.Rear)
            {
                FillSector(drawList, groundCenter, centerScreen, rotation + quarter + half, half, radius, green);
            }
        }

        var lineColor = Rgba(255, 255, 255, _config.LineAlpha);
        DrawDivider(drawList, groundCenter, centerScreen, rotation - quarter, radius, lineColor, thickness);
        DrawDivider(drawList, groundCenter, centerScreen, rotation + quarter, radius, lineColor, thickness);
        DrawDivider(drawList, groundCenter, centerScreen, rotation + quarter + half, radius, lineColor, thickness);
        DrawDivider(drawList, groundCenter, centerScreen, rotation - quarter - half, radius, lineColor, thickness);
        DrawRing(drawList, groundCenter, radius, lineColor, thickness);

        if (_config.ShowLabel && requirement != PositionalRequirement.None && !satisfied)
        {
            DrawHintLabel(drawList, centerScreen, requirement);
        }
    }

    private void PollHotkey()
    {
        var down = KeyState[VirtualKey.MENU] && KeyState[VirtualKey.Q];
        if (down && !_hotkeyWasDown)
        {
            _config.Enabled = !_config.Enabled;
            _config.Save();
        }

        _hotkeyWasDown = down;
    }

    private static unsafe uint ReadComboNextAction()
    {
        var manager = ActionManager.Instance();
        if (manager == null)
        {
            return 0u;
        }

        var combo = manager->Combo;
        return combo.Timer > 0f ? combo.Action : 0u;
    }

    /// <summary>
    /// 取模型包围盒中心。游戏渲染目标圈用的是这个点，而不是 GameObject.Position
    /// （大体型目标两者可差数码）。失败时返回 false 由调用方回退。
    /// </summary>
    private static unsafe bool TryGetModelCenter(IGameObject target, out Vector3 center)
    {
        center = default;

        var address = target.Address;
        if (address == nint.Zero)
        {
            return false;
        }

        var native = (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)address;
        var result = default(FFXIVClientStructs.FFXIV.Common.Math.Vector3);
        native->GetCenterPosition(&result);

        if (float.IsNaN(result.X) || float.IsNaN(result.Y) || float.IsNaN(result.Z))
        {
            return false;
        }

        var value = new Vector3(result.X, result.Y, result.Z);
        if (value == Vector3.Zero)
        {
            return false;
        }

        center = value;
        return true;
    }

    private static PositionalRequirement RequirementFromCombo(uint nextAction) => nextAction switch
    {
        HuntersSting => PositionalRequirement.Flank,
        FlankstingStrike => PositionalRequirement.Flank,
        FlanksbaneFang => PositionalRequirement.Flank,
        SwiftskinsSting => PositionalRequirement.Rear,
        HindstingStrike => PositionalRequirement.Rear,
        HindsbaneFang => PositionalRequirement.Rear,
        _ => PositionalRequirement.None,
    };

    /// <summary>
    /// 站错：持续满强度显示绿区，直到下一个身位需求出现；
    /// 站对：保持 CorrectHoldSeconds 秒，然后在 FadeSeconds 内淡出。
    /// </summary>
    private float EvaluateHintAlpha(PositionalRequirement requirement, bool satisfied)
    {
        if (requirement == PositionalRequirement.None)
        {
            _satisfiedSince = null;
            return 0f;
        }

        if (!satisfied)
        {
            _satisfiedSince = null;
            return _config.HintAlpha;
        }

        var now = DateTime.UtcNow;
        _satisfiedSince ??= now;

        var elapsed = (now - _satisfiedSince.Value).TotalSeconds;
        var hold = Math.Max(0f, _config.CorrectHoldSeconds);

        if (elapsed < hold)
        {
            return _config.HintAlpha;
        }

        if (elapsed < hold + FadeSeconds)
        {
            return _config.HintAlpha * (float)(1.0 - ((elapsed - hold) / FadeSeconds));
        }

        return 0f;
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

            if (!GameGui.WorldToScreen(world, out var screen, out var inView) || !inView)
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
        uint color,
        float thickness)
    {
        var world = worldCenter + new Vector3(MathF.Sin(angle) * radius, 0f, MathF.Cos(angle) * radius);
        if (GameGui.WorldToScreen(world, out var screen, out var inView) && inView)
        {
            drawList.AddLine(screenCenter, screen, color, thickness);
        }
    }

    private void DrawRing(ImDrawListPtr drawList, Vector3 worldCenter, float radius, uint color, float thickness)
    {
        const int segments = 48;
        Vector2? previous = null;

        for (var i = 0; i <= segments; i++)
        {
            var angle = MathF.Tau * i / segments;
            var world = worldCenter + new Vector3(MathF.Sin(angle) * radius, 0f, MathF.Cos(angle) * radius);

            if (!GameGui.WorldToScreen(world, out var screen, out var inView) || !inView)
            {
                previous = null;
                continue;
            }

            if (previous.HasValue)
            {
                drawList.AddLine(previous.Value, screen, color, thickness);
            }

            previous = screen;
        }
    }

    private static void DrawHintLabel(ImDrawListPtr drawList, Vector2 centerScreen, PositionalRequirement requirement)
    {
        var text = requirement == PositionalRequirement.Flank ? "需要侧面" : "需要背面";
        var size = ImGui.CalcTextSize(text);
        var position = centerScreen + new Vector2(-size.X / 2f, -44f);

        drawList.AddText(position + new Vector2(1f, 1f), 0xCC000000, text);
        drawList.AddText(position, Rgba(90, 235, 140, 1f), text);
    }

    private static uint Rgba(byte r, byte g, byte b, float alpha)
    {
        var a = (uint)(Math.Clamp(alpha, 0f, 1f) * 255f);
        return (a << 24) | ((uint)b << 16) | ((uint)g << 8) | r;
    }
}
