using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class PantryGameplay
{
    private const float MechanicEffectDuration = 1.65f;
    private const float GunFlyoverTime = .70f;
    private enum MechanicEffectKind { Hammer, Key, Knife, FireIce, Spider, Cave, Vine, Bomb, Crate, Armor,
        Gate, Collector, Fortress, Worm, Symmetric, Reveal, Big, Lake, SuperCave, IceCover, Piercing, Gun, Ufo }
    private sealed class MechanicEffect
    {
        public MechanicEffectKind Kind;
        public int Cell;
        public Vector2 Origin;
        public Vector2 Target;
        public Rect Area;
        public Color Color;
        public float StartedAt;
        public float EndAt;
        public int ShotsPlayed;
        public readonly List<(Rect Bounds, Color Color)> Pixels = new List<(Rect, Color)>();
    }
    private readonly List<MechanicEffect> mechanicEffects = new List<MechanicEffect>();
    private bool mechanicEffectsEnabled;
    private bool[] hiddenPixelEffectSeen;
    private float mechanicPauseStartedAt = float.NaN;
    private float mechanicPauseUntil;
    private bool MechanicCinematicActive => !float.IsNaN(mechanicPauseStartedAt) && Time.unscaledTime < mechanicPauseUntil;
    private bool HasMechanicEffects => mechanicEffects.Exists(effect => effect.EndAt > Time.unscaledTime);

    private void ResetMechanicEffects()
    {
        mechanicEffects.Clear();
        mechanicEffectsEnabled = false;
        hiddenPixelEffectSeen = null;
        mechanicPauseStartedAt = float.NaN;
        mechanicPauseUntil = 0f;
    }

    private void EnableMechanicEffects()
    {
        hiddenPixelEffectSeen = new bool[board.Length];
        for (var cell = 0; cell < board.Length; cell++)
            if (pixelRules[cell] == PixelRule.Hidden) hiddenPixelEffectSeen[cell] = IsExposed(cell);
        mechanicEffectsEnabled = true;
    }

    private Vector2 MechanicCellCenter(int cell) => CellPosition(cell) + Vector2.one * (CellPitch * .5f);
    private Rect MechanicCellArea(int cell, int width = 1, int height = 1) =>
        new Rect(CellPosition(cell), new Vector2(width * CellPitch, height * CellPitch));

    private MechanicEffect AddMechanicEffect(MechanicEffectKind kind, int cell, Color color, Vector2? target = null,
        Rect? area = null, Vector2? origin = null, bool cinematic = false)
    {
        if (!mechanicEffectsEnabled || cell < 0 || cell >= board.Length)
            return null;
        var now = Time.unscaledTime;
        var end = target ?? MechanicCellCenter(cell);
        var existing = mechanicEffects.Find(effect => effect.Kind == kind && effect.Cell == cell &&
            effect.Target == end && effect.EndAt > now);
        if (existing != null)
            existing.EndAt = now + MechanicEffectDuration;
        else
        {
            existing = new MechanicEffect { Kind = kind, Cell = cell, Color = color,
                Origin = origin ?? MechanicCellCenter(cell), Target = end,
                Area = area ?? MechanicCellArea(cell), StartedAt = now, EndAt = now + MechanicEffectDuration };
            mechanicEffects.Add(existing);
        }
        if (cinematic)
        {
            if (float.IsNaN(mechanicPauseStartedAt)) mechanicPauseStartedAt = now;
            mechanicPauseUntil = Mathf.Max(mechanicPauseUntil, now + MechanicEffectDuration);
            PlaySound(SoundCue.Booster);
        }
        return existing;
    }

    private bool BoardBoosterSelected => booster == Booster.Gun || booster == Booster.Ufo;
    private bool BoosterTargeting => booster == Booster.CherryPick || BoardBoosterSelected;

    private void DrawBoosterTargetFocus()
    {
        if (Event.current.type != EventType.Repaint)
            return;
        var focus = BoardBoosterSelected ? BoardFrameBounds(MapArea) : PendingLaneArea(out _);
        DimOutside(focus, new Color(0, 0, 0, .76f));
    }

    private MechanicEffect BeginBoardBoosterEffect(int selected, Booster mode, Color color)
    {
        var kind = mode == Booster.Ufo ? MechanicEffectKind.Ufo : MechanicEffectKind.Gun;
        return AddMechanicEffect(kind, selected, color, origin: BoosterBounds(mode, laneBoosterTop).center, cinematic: true);
    }

    private void CaptureBoosterTarget(MechanicEffect effect, int cell, int owner)
    {
        if (effect == null || pixelHp[owner] <= 0)
            return;
        var area = MechanicCellArea(cell);
        if (bigWidths != null && bigWidths[owner] > 0)
            area = MechanicCellArea(owner, bigWidths[owner], bigHeights[owner]);
        else if (owner == bigPixel)
            area = MechanicCellArea(owner, 2, 2);
        effect.Pixels.Add((area, GetPixelColor(owner, board[cell])));
    }

    private void FinishBoardBoosterTargets(MechanicEffect effect)
    {
        if (effect == null)
            return;
        if (effect.Kind == MechanicEffectKind.Ufo)
        {
            effect.Pixels.Sort((a, b) => (a.Bounds.center - effect.Target).sqrMagnitude
                .CompareTo((b.Bounds.center - effect.Target).sqrMagnitude));
            var duration = Mathf.Clamp(1.5f + effect.Pixels.Count * .025f, MechanicEffectDuration, 4.2f);
            effect.EndAt = effect.StartedAt + duration;
            mechanicPauseUntil = Mathf.Max(mechanicPauseUntil, effect.EndAt);
        }
        else
        {
            var heading = GunFlyoverHeading(effect);
            effect.Pixels.Sort((a, b) => Vector2.Dot(a.Bounds.center, heading)
                .CompareTo(Vector2.Dot(b.Bounds.center, heading)));
        }
    }

    private void UpdateMechanicEffects(float now)
    {
        foreach (var effect in mechanicEffects)
        {
            if (effect.Kind != MechanicEffectKind.Gun && effect.Kind != MechanicEffectKind.Ufo)
                continue;
            var progress = (now - effect.StartedAt) / (effect.EndAt - effect.StartedAt);
            while (effect.ShotsPlayed < effect.Pixels.Count &&
                progress >= BoosterImpactTime(effect, effect.ShotsPlayed) - .045f)
            {
                effect.ShotsPlayed++;
                PlaySound(SoundCue.Shot);
            }
        }
        mechanicEffects.RemoveAll(effect => now >= effect.EndAt);
        if (!float.IsNaN(mechanicPauseStartedAt) && now >= mechanicPauseUntil)
        {
            ShiftWorkerTimers(mechanicPauseStartedAt, 1f, now - mechanicPauseStartedAt);
            mechanicPauseStartedAt = float.NaN;
        }
    }

    private void PresentPixelMechanicHit(int cell)
    {
        if (!mechanicEffectsEnabled) return;
        var rule = pixelRules[cell];
        var color = BlockColor(board[cell]);
        if (rule == PixelRule.Key || rule == PixelRule.HiddenKey || rule == PixelRule.Knife)
        {
            if (pixelHp[cell] > 1) return;
            var kind = rule == PixelRule.Knife ? MechanicEffectKind.Knife : MechanicEffectKind.Key;
            var matched = false;
            var keyColor = campaignKeyColors != null && cell < campaignKeyColors.Length ? campaignKeyColors[cell] : Empty;
            for (var lane = 0; lane < pending.Length; lane++)
                for (var row = 0; row < pending[lane].Count; row++)
                {
                    var plane = pending[lane][row];
                    var affected = kind == MechanicEffectKind.Knife ? plane.Rule == BlockRule.Wrapped :
                        (plane.LockCount > 0 && plane.LockColor == keyColor) ||
                        (keyColor == Empty && plane.Rule == BlockRule.Locked);
                    if (!affected) continue;
                    AddMechanicEffect(kind, cell, color, PendingAircraftPosition(lane, row));
                    matched = true;
                    if (kind == MechanicEffectKind.Key) return;
                }
            if (!matched) AddMechanicEffect(kind, cell, color);
            return;
        }
        if (rule == PixelRule.Hammer && pixelHp[cell] == 1)
        {
            foreach (var wood in woodBarriers)
                if (wood.Hp > 0)
                {
                    var woodArea = MechanicCellArea(wood.Anchor, wood.Width, wood.Height);
                    AddMechanicEffect(MechanicEffectKind.Hammer, wood.Anchor, color, target: woodArea.center,
                        area: woodArea, origin: MechanicCellCenter(cell), cinematic: true);
                    return;
                }
        }
        var kindForRule = rule switch
        {
            PixelRule.Spider => (MechanicEffectKind?)MechanicEffectKind.Spider,
            PixelRule.Ice => MechanicEffectKind.FireIce,
            PixelRule.Cave => MechanicEffectKind.Cave,
            PixelRule.Hidden => MechanicEffectKind.Reveal,
            PixelRule.Big => MechanicEffectKind.Big,
            PixelRule.Wood => MechanicEffectKind.Hammer,
            PixelRule.Hammer => MechanicEffectKind.Hammer,
            PixelRule.Worm => MechanicEffectKind.Worm,
            PixelRule.Crate => MechanicEffectKind.Crate,
            PixelRule.Armor => MechanicEffectKind.Armor,
            PixelRule.Bomb => MechanicEffectKind.Bomb,
            PixelRule.Symmetric => MechanicEffectKind.Symmetric,
            PixelRule.FortressCore => MechanicEffectKind.Fortress,
            _ => null
        };
        if (kindForRule.HasValue)
            AddMechanicEffect(kindForRule.Value, cell, color,
                cinematic: rule == PixelRule.Hammer);
        if (rule == PixelRule.Normal && pixelHp[cell] > 1)
            AddMechanicEffect(MechanicEffectKind.Big, cell, color);
        if (pixelHp[cell] != 1) return;
        if (fortressGuards != null && Array.IndexOf(fortressGuards, cell) >= 0)
            AddMechanicEffect(MechanicEffectKind.Fortress, cell, color);
        foreach (var ice in iceCovers)
            if (!ice.Open && Array.IndexOf(ice.Borders, cell) >= 0)
                AddMechanicEffect(MechanicEffectKind.IceCover, ice.Anchor, new Color32(92, 213, 247, 255),
                    area: MechanicCellArea(ice.Anchor, ice.Width, ice.Height), origin: MechanicCellCenter(cell));
        foreach (var cave in pixelCaves)
            if (!cave.Open && cave.Blockers != null && Array.IndexOf(cave.Blockers, cell) >= 0)
                AddMechanicEffect(cave.IsGate ? MechanicEffectKind.Gate : MechanicEffectKind.Cave,
                    cave.Anchor, color, origin: MechanicCellCenter(cell));
        for (var direction = 0; direction < 4; direction++)
        {
            var neighbor = cell + (direction == 0 ? -Size : direction == 1 ? Size : direction == 2 ? -1 : 1);
            if (neighbor < 0 || neighbor >= board.Length ||
                Mathf.Abs(neighbor % Size - cell % Size) + Mathf.Abs(neighbor / Size - cell / Size) != 1) continue;
            if (pixelRules[neighbor] == PixelRule.Lake)
                AddMechanicEffect(MechanicEffectKind.Lake, neighbor, new Color32(71, 166, 233, 255));
        }
    }

    private void PresentHiddenPixelReveals()
    {
        if (!mechanicEffectsEnabled || hiddenPixelEffectSeen == null) return;
        for (var cell = 0; cell < board.Length; cell++)
            if (pixelRules[cell] == PixelRule.Hidden && board[cell] != Empty && !hiddenPixelEffectSeen[cell] && IsExposed(cell))
            {
                hiddenPixelEffectSeen[cell] = true;
                AddMechanicEffect(MechanicEffectKind.Reveal, cell, BlockColor(board[cell]));
            }
    }

    private static string MechanicEffectSprite(MechanicEffectKind kind) => kind switch
    {
        MechanicEffectKind.Hammer => "12", MechanicEffectKind.Key => "4", MechanicEffectKind.Knife => "20.1",
        MechanicEffectKind.FireIce => "19.1", MechanicEffectKind.Spider => "16.1", MechanicEffectKind.Cave => "13",
        MechanicEffectKind.Vine => "22", MechanicEffectKind.Bomb => "30", MechanicEffectKind.Crate => "25",
        MechanicEffectKind.Armor => "27", MechanicEffectKind.Gate => "29", MechanicEffectKind.Collector => "26",
        MechanicEffectKind.Fortress => "33", MechanicEffectKind.Worm => "23", MechanicEffectKind.Symmetric => "31",
        MechanicEffectKind.Reveal => "3", MechanicEffectKind.Big => "7", MechanicEffectKind.Lake => "18",
        MechanicEffectKind.SuperCave => "24", MechanicEffectKind.IceCover => "14", MechanicEffectKind.Piercing => "32", _ => null
    };

    private void DrawMechanicEffects()
    {
        if (Event.current.type != EventType.Repaint) return;
        var now = Time.unscaledTime;
        foreach (var effect in mechanicEffects)
        {
            if (now >= effect.EndAt) continue;
            var age = now - effect.StartedAt;
            var progress = Mathf.Clamp01(age / MechanicEffectDuration);
            var fade = Mathf.Clamp01((effect.EndAt - now) / .4f);
            var previousColor = GUI.color;
            GUI.color = new Color(1, 1, 1, fade);
            if (effect.Kind == MechanicEffectKind.Hammer) DrawHammerEffect(effect, progress, fade);
            else if (effect.Kind == MechanicEffectKind.Gun || effect.Kind == MechanicEffectKind.Ufo)
                DrawBoardBoosterEffect(effect, age / (effect.EndAt - effect.StartedAt), fade);
            else if (effect.Kind == MechanicEffectKind.Key || effect.Kind == MechanicEffectKind.Knife)
                DrawCollectionEffect(effect, progress, fade);
            else DrawPixelMechanicEffect(effect, progress, fade);
            GUI.color = previousColor;
        }
    }

    private void DrawHammerEffect(MechanicEffect effect, float progress, float fade)
    {
        const float impact = .58f;
        if (progress < impact)
        {
            PaintMechanic(effect.Area, "12.1");
            DrawEffectRing(effect.Target, new Color(1, .82f, .3f, fade * .65f),
                18 + Mathf.Sin(progress * Mathf.PI * 4) * 4, 2);
            DrawArtShadow(effect.Area, Texture2D.whiteTexture, ScaleMode.StretchToFill, 5f, .6f + progress);
        }
        var size = Mathf.Clamp(Mathf.Max(effect.Area.width, effect.Area.height) * 2f, 108, 164);
        var drop = Mathf.Clamp01(progress / impact);
        drop *= drop;
        var landing = effect.Target + new Vector2(-size * .18f, -size * .3f);
        var sky = new Vector2(landing.x - 65, Mathf.Min(screenBounds.yMin, MapArea.yMin) - size);
        var point = Vector2.Lerp(sky, landing, drop);
        if (progress >= impact) point.y -= Mathf.Sin(Mathf.Clamp01((progress - impact) / .3f) * Mathf.PI) * 22;
        var bounds = new Rect(point.x - size * .5f, point.y - size * .5f, size, size);
        var matrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Lerp(-28, 24, drop), point);
        PaintMechanic(bounds, "12", fit: true, shadow: true);
        GUI.matrix = matrix;
        if (progress >= impact)
        {
            var burst = (progress - impact) / (1f - impact);
            DrawEffectBurst(effect.Target, new Color32(199, 133, 68, 255), burst, fade, 68);
            DrawEffectRing(effect.Target, new Color(1, .9f, .55f, fade), 18 + burst * 54, 3);
        }
    }

    private void DrawCollectionEffect(MechanicEffect effect, float progress, float fade)
    {
        var travel = Mathf.SmoothStep(0, 1, Mathf.Clamp01((progress - .12f) / .6f));
        var point = Vector2.Lerp(effect.Origin, effect.Target, travel);
        point.y -= Mathf.Sin(travel * Mathf.PI) * 70;
        if (progress < .7f && effect.Target != effect.Origin)
            PaintMechanic(new Rect(effect.Target.x - 25, effect.Target.y - 25, 50, 50),
                effect.Kind == MechanicEffectKind.Key ? "4.1" : "20", effect.Color, fit: true);
        var size = Mathf.Lerp(35, 66, Mathf.Sin(Mathf.Clamp01(progress / .7f) * Mathf.PI));
        var matrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(effect.Kind == MechanicEffectKind.Key ? travel * 150 : Mathf.Sin(travel * Mathf.PI) * -75, point);
        PaintMechanic(new Rect(point.x - size * .5f, point.y - size * .5f, size, size), MechanicEffectSprite(effect.Kind), fit: true, shadow: true);
        GUI.matrix = matrix;
        if (progress > .65f) DrawEffectBurst(effect.Target, effect.Color, (progress - .65f) / .35f, fade, 48);
    }

    private static float BoosterImpactTime(MechanicEffect effect, int index)
    {
        var ufo = effect.Kind == MechanicEffectKind.Ufo;
        var fraction = effect.Pixels.Count == 1 ? .5f : index / (float)(effect.Pixels.Count - 1);
        if (ufo)
            return Mathf.Lerp(.29f, .83f, fraction);
        return Mathf.Lerp(GunFlyoverTime - .17f, GunFlyoverTime + .12f, fraction);
    }

    private static Vector2 GunFlyoverHeading(MechanicEffect effect)
    {
        var delta = effect.Target - effect.Origin;
        var side = delta.x < 0f ? -1f : 1f;
        return new Vector2(side * Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y) * .5f), delta.y).normalized;
    }

    private static Vector2 GunFlightPoint(MechanicEffect effect, Vector2 heading, float progress)
    {
        if (progress >= GunFlyoverTime)
            return effect.Target + heading * (140f * Mathf.InverseLerp(GunFlyoverTime, 1f, progress));
        var control = effect.Target - heading * (Vector2.Distance(effect.Origin, effect.Target) * .43f);
        var travel = Mathf.Clamp01(progress / GunFlyoverTime);
        return Vector2.Lerp(Vector2.Lerp(effect.Origin, control, travel), Vector2.Lerp(control, effect.Target, travel), travel);
    }

    private void DrawBoardBoosterEffect(MechanicEffect effect, float progress, float fade)
    {
        var ufo = effect.Kind == MechanicEffectKind.Ufo;
        var heading = ufo ? Vector2.zero : GunFlyoverHeading(effect);
        var hover = new Vector2(Mathf.Clamp(effect.Target.x, MapArea.xMin + 50f, MapArea.xMax - 50f),
            Mathf.Max(MapArea.yMin + 14f, effect.Target.y - 72f));
        var actor = ufo
            ? Vector2.Lerp(Vector2.Lerp(effect.Origin, hover, Mathf.SmoothStep(0f, 1f, progress / .23f)),
                new Vector2(hover.x + 70f, screenBounds.yMin - 60f), Mathf.SmoothStep(0f, 1f, (progress - .85f) / .15f))
            : GunFlightPoint(effect, heading, progress);
        if (ufo)
            actor.y += Mathf.Sin(progress * Mathf.PI * 8f) * 4f;

        for (var index = 0; index < effect.Pixels.Count; index++)
        {
            if (progress >= BoosterImpactTime(effect, index))
                continue;
            var pixel = effect.Pixels[index];
            DrawBrickEffect(pixel.Bounds, pixel.Color);
        }

        var size = Mathf.SmoothStep(22f, 108f, progress / .22f);
        if (ufo)
            DrawBoosterUfo(actor, size, fade);
        else
        {
            var matrix = GUI.matrix;
            var tangent = progress < GunFlyoverTime
                ? GunFlightPoint(effect, heading, progress + .005f) - actor : heading;
            var angle = Mathf.Atan2(tangent.x, -tangent.y) * Mathf.Rad2Deg;
            GUI.matrix = HomeItemRotation(matrix, actor, angle);
            DrawAircraft(new Rect(actor.x - size * .5f, actor.y - size * .5f, size, size), effect.Color, 0, shadow: true);
            GUI.matrix = matrix;
        }

        const float shotFlightTime = .075f;
        var duration = effect.EndAt - effect.StartedAt;
        var shotDuration = shotFlightTime / duration;
        for (var index = 0; index < effect.Pixels.Count; index++)
        {
            var pixel = effect.Pixels[index];
            var hitAt = BoosterImpactTime(effect, index);
            var age = (progress - hitAt) * duration;
            var target = pixel.Bounds.center;
            if (age >= -shotFlightTime && age < .04f)
            {
                var launch = hitAt - shotDuration;
                var from = ufo ? actor + new Vector2(0, 16f) : GunFlightPoint(effect, heading, launch) + heading * 25f;
                var travel = Mathf.InverseLerp(-shotFlightTime, 0f, age);
                var head = Vector2.Lerp(from, target, travel);
                var tail = ufo ? from : Vector2.Lerp(from, target, Mathf.Max(0f, travel - .25f));
                var glow = ufo ? new Color(.36f, .83f, 1f, .72f) : new Color(1f, .64f, .19f, .85f);
                DrawEffectBeam(tail, head, glow, ufo ? 7f : 5f);
                DrawEffectBeam(tail, head, Color.white, 2f);
            }
            if (age >= 0f && age < .16f)
            {
                var impact = age / .16f;
                var flash = Color.Lerp(pixel.Color, Color.white, .72f);
                flash.a = 1f - impact;
                PaintPopupLayer(new Rect(target.x - 4f, target.y - 4f, 8f, 8f), flash, 4f);
                DrawEffectBurst(target, pixel.Color, impact, flash.a, Mathf.Min(18f, pixel.Bounds.width));
            }
        }

    }

    private static void DrawBoosterUfo(Vector2 point, float size, float fade)
    {
        var scale = size / 100f;
        var matrix = GUI.matrix;
        GUI.matrix = matrix * Matrix4x4.TRS(point, Quaternion.identity, new Vector3(scale, scale, 1));
        PaintPopupLayer(new Rect(-20, -36, 40, 45), new Color(.16f, .48f, .22f, fade), 20);
        PaintPopupLayer(new Rect(-17, -33, 34, 37), new Color(.38f, .84f, .29f, fade), 17);
        PaintPopupLayer(new Rect(-11, -28, 6, 14), new Color(.82f, .99f, .69f, fade), 3);
        PaintPopupLayer(new Rect(-49, -11, 98, 32), new Color(.22f, .2f, .42f, fade), 16);
        PaintPopupLayer(new Rect(-46, -11, 92, 21), new Color(.61f, .67f, .9f, fade), 10);
        PaintPopupLayer(new Rect(-39, 5, 78, 5), new Color(.63f, .94f, .4f, fade), 2);
        PaintPopupLayer(new Rect(-12, 13, 24, 10), new Color(.54f, .95f, 1f, fade), 5);
        GUI.matrix = matrix;
    }

    private void DrawPixelMechanicEffect(MechanicEffect effect, float progress, float fade)
    {
        var color = effect.Color;
        if (effect.Kind == MechanicEffectKind.FireIce) color = Color.Lerp(new Color32(88, 214, 255, 255), new Color32(255, 125, 35, 255), progress);
        if (effect.Kind == MechanicEffectKind.Vine) color = new Color32(88, 196, 67, 255);
        if (effect.Kind == MechanicEffectKind.Lake) color = new Color32(75, 176, 243, 255);
        var size = Mathf.Clamp(Mathf.Max(effect.Area.width, effect.Area.height), 24, 66);
        var icon = new Rect(effect.Target.x - size * .5f, effect.Target.y - size * .5f - progress * 15, size, size);
        var matrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Sin(progress * Mathf.PI * 3) * 12 * (1 - progress), icon.center);
        var shatters = effect.Kind == MechanicEffectKind.Crate || effect.Kind == MechanicEffectKind.Armor ||
            effect.Kind == MechanicEffectKind.Gate || effect.Kind == MechanicEffectKind.Cave ||
            effect.Kind == MechanicEffectKind.SuperCave || effect.Kind == MechanicEffectKind.IceCover ||
            effect.Kind == MechanicEffectKind.Big || effect.Kind == MechanicEffectKind.Bomb || effect.Kind == MechanicEffectKind.Fortress;
        if (effect.Kind != MechanicEffectKind.Lake)
        {
            if (shatters && progress > .25f)
                DrawMechanicFragments(effect, icon, Mathf.Clamp01((progress - .25f) / .75f));
            else
                PaintMechanic(icon, MechanicEffectSprite(effect.Kind), color, fit: true);
        }
        GUI.matrix = matrix;
        DrawEffectRing(effect.Target, new Color(color.r, color.g, color.b, fade * .75f), size * .45f + progress * 30, 2);
        if (effect.Origin != effect.Target && (effect.Kind == MechanicEffectKind.Collector ||
            effect.Kind == MechanicEffectKind.Gate || effect.Kind == MechanicEffectKind.Symmetric ||
            effect.Kind == MechanicEffectKind.Piercing || effect.Kind == MechanicEffectKind.IceCover))
            DrawEffectBeam(effect.Origin, Vector2.Lerp(effect.Origin, effect.Target, Mathf.Clamp01(progress * 2)),
                new Color(color.r, color.g, color.b, fade * .7f), 4);
        if (effect.Kind == MechanicEffectKind.Spider)
            DrawEffectBeam(new Vector2(MapArea.xMin + 25, MapArea.yMin - 8), effect.Target, new Color(1, .85f, .35f, fade), 3);
        if (effect.Kind == MechanicEffectKind.Vine)
        {
            var slash = Vector2.Lerp(effect.Area.min, effect.Area.max, Mathf.SmoothStep(0, 1, progress));
            PaintMechanic(new Rect(slash.x - 24, slash.y - 24, 48, 48), "20.1", fit: true);
        }
        DrawEffectBurst(effect.Target, color, progress, fade, effect.Kind == MechanicEffectKind.Bomb ? 76 : 32);
    }

    private void DrawMechanicFragments(MechanicEffect effect, Rect bounds, float progress)
    {
        var texture = MechanicTexture(MechanicEffectSprite(effect.Kind), effect.Color);
        if (texture == null) return;
        var side = bounds.width * .5f;
        for (var row = 0; row < 2; row++)
            for (var column = 0; column < 2; column++)
            {
                var dx = column == 0 ? -1f : 1f;
                var dy = row == 0 ? -1f : 1f;
                var rect = new Rect(bounds.x + column * side + dx * progress * 28,
                    bounds.y + row * side + dy * progress * 18 + progress * progress * 23, side, side);
                GUI.DrawTextureWithTexCoords(rect, texture, new Rect(column * .5f, (1 - row) * .5f, .5f, .5f), true);
            }
    }

    private static void DrawEffectRing(Vector2 center, Color color, float radius, float width)
    {
        const int sides = 28;
        for (var index = 0; index < sides; index++)
        {
            var angle = index * Mathf.PI * 2 / sides;
            var next = (index + 1) * Mathf.PI * 2 / sides;
            DrawEffectBeam(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius,
                center + new Vector2(Mathf.Cos(next), Mathf.Sin(next)) * radius, color, width);
        }
    }

    private static void DrawEffectBeam(Vector2 from, Vector2 to, Color color, float width)
    {
        var matrix = GUI.matrix;
        var delta = to - from;
        GUI.matrix = HomeItemRotation(matrix, from, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
        Fill(new Rect(from.x, from.y - width * .5f, delta.magnitude, width), color);
        GUI.matrix = matrix;
    }

    private static void DrawEffectBurst(Vector2 center, Color color, float progress, float fade, float distance)
    {
        for (var index = 0; index < 9; index++)
        {
            var angle = index * Mathf.PI * 2 / 9;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            var point = center + direction * (6 + distance * progress);
            point.y += 16 * progress * progress;
            var size = Mathf.Lerp(7, 2, progress);
            var ink = Color.Lerp(color, Color.white, index % 2 == 0 ? .5f : 0f); ink.a *= fade;
            PaintPopupLayer(new Rect(point.x - size * .5f, point.y - size * .5f, size, size), ink, 2f);
        }
    }
}
