using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Awaken.TG.Assets;
using Awaken.TG.Main.General.Caches;
using Awaken.TG.Main.Heroes.CharacterSheet.Map;
using Awaken.TG.Main.Heroes.CharacterSheet.Map.Markers;
using Awaken.TG.Main.Stories.Quests;
using Awaken.TG.Main.Stories.Quests.Objectives;
using Awaken.TG.MVC;
using Awaken.TG.MVC.Domains;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace MapQuestTooltip
{
    [BepInPlugin("MapQuestTooltip", "Map Quest Tooltip", "1.2.0")]
    public class Plugin : BaseUnityPlugin
    {
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> ShowAllObjectives;
        internal static ConfigEntry<bool> HideOtherRegions;
        internal static ConfigEntry<float> TextScale;
        internal static ConfigEntry<float> MergeDistance;
        internal static ManualLogSource Log;

        // Current tooltip state, set by the patches, drawn in OnGUI.
        internal static string Text;
        internal static MapMarker Marker;
        internal static MapSceneUI SceneUI;
        internal static VCMapTooltip GameTooltip;

        private GUIStyle _box;
        private int _styleFor = -1;

        private void Awake()
        {
            Log = Logger;
            const string k = "1. General";
            Enabled = Config.Bind(k, "Enabled", true,
                "Hovering a quest marker on the map shows its active objectives next to the mouse.");
            ShowAllObjectives = Config.Bind(k, "ShowAllObjectives", true,
                "true = list every active objective of the quest (the ones at this marker are white and marked with ►). false = only the objectives at this marker.");
            HideOtherRegions = Config.Bind(k, "HideOtherRegions", true,
                "true = quest objectives located in another region are not drawn on the current region's map, and quest markers no longer float off-map on other map tabs. Dungeons and interiors are not affected.");
            TextScale = Config.Bind(k, "TextScale", 1f, new ConfigDescription(
                "Tooltip text size (1 = default).", new AcceptableValueRange<float>(0.6f, 2f)));
            MergeDistance = Config.Bind(k, "MergeDistance", 3f, new ConfigDescription(
                "Overlapping markers: other quest markers within this many meters are added to the same tooltip.",
                new AcceptableValueRange<float>(0f, 50f)));
            new Harmony("MapQuestTooltip").PatchAll();
            Log.LogInfo("Loaded.");
        }

        internal static void Clear()
        {
            Text = null;
            Marker = null;
        }

        private bool StillPointing()
        {
            if (Text == null || Marker == null) return false;
            if (Marker.HasBeenDiscarded) return false;
            if (GameTooltip == null || !GameTooltip.isActiveAndEnabled) return false;
            if (SceneUI == null || SceneUI.HasBeenDiscarded) return false;
            return SceneUI.PointedMarker == Marker;
        }

        private void OnGUI()
        {
            if (Text == null) return;
            bool ok;
            try { ok = StillPointing(); } catch { ok = false; }
            if (!ok) { Clear(); return; }

            float scale = Screen.height / 1080f * TextScale.Value;
            int body = Mathf.RoundToInt(20f * scale);
            if (_box == null || _styleFor != body)
            {
                _styleFor = body;
                var bg = new Texture2D(1, 1);
                bg.SetPixel(0, 0, new Color(0.05f, 0.045f, 0.04f, 0.92f));
                bg.Apply();
                _box = new GUIStyle(GUI.skin.box)
                {
                    richText = true,
                    wordWrap = true,
                    alignment = TextAnchor.UpperLeft,
                    fontSize = body,
                    padding = new RectOffset(
                        Mathf.RoundToInt(14 * scale), Mathf.RoundToInt(14 * scale),
                        Mathf.RoundToInt(10 * scale), Mathf.RoundToInt(12 * scale)),
                };
                _box.normal.background = bg;
                _box.normal.textColor = new Color(0.82f, 0.80f, 0.76f);
            }

            var content = new GUIContent(Text);
            float maxW = 520f * scale;
            float w = Mathf.Min(maxW, _box.CalcSize(content).x + 2f);
            float h = _box.CalcHeight(content, w);

            // GUI y grows downwards, Input y grows upwards.
            Vector2 mouse = Input.mousePosition;
            float x = mouse.x + 22f * scale;
            float y = Screen.height - mouse.y + 22f * scale;
            if (x + w > Screen.width - 8f) x = mouse.x - w - 16f * scale; // flip to the left
            if (y + h > Screen.height - 8f) y = Screen.height - h - 8f;
            if (x < 8f) x = 8f;
            if (y < 8f) y = 8f;

            GUI.depth = -1000;
            GUI.Box(new Rect(x, y, w, h), content, _box);
        }
    }

    internal static class Quests
    {
        private static readonly Regex UnsupportedTags =
            new Regex(@"<(?!/?(b|i|color)\b)[^>]*>", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// True when every visible marker target of this objective lies in another open-world region.
        internal static bool InOtherRegion(Objective o)
        {
            if (!Plugin.HideOtherRegions.Value || o == null) return false;
            var active = World.Services.Get<SceneService>()?.ActiveSceneRef;
            if (active == null || !active.IsSet) return false;
            var cache = ScenesCache.Get;
            if (cache == null) return false;
            SceneReference here = cache.GetOpenWorldRegion(active);
            if (here == null || !here.IsSet) return false;

            var data = o.MarkersData;
            if (data == null) return false;
            bool any = false;
            foreach (var d in data)
            {
                if (!d.MarkerVisible) continue;
                SceneReference region = d.OpenWorldScene;
                if (region == null || !region.IsSet) return false; // unknown: keep the game's behaviour
                if (region == here) return false;
                any = true;
            }
            return any;
        }

        private static bool IsHere(MapMarker m, MapMarker hovered, float near2)
        {
            if (m == hovered) return true;
            var g = hovered.Grounded;
            if (g != null && m.Grounded == g) return true;
            return near2 > 0f && (m.Position - hovered.Position).sqrMagnitude <= near2;
        }

        private static string Clean(string s) => UnsupportedTags.Replace(s, "").Trim();

        internal static string Build(MapMarker hovered)
        {
            var quests = new List<Quest>();
            var hereObjectives = new HashSet<Objective>();
            if (hovered.GenericParentModel is Objective own && own.ParentModel != null && !InOtherRegion(own))
            {
                quests.Add(own.ParentModel);
                hereObjectives.Add(own);
            }

            float near = Plugin.MergeDistance.Value;
            float near2 = near * near;
            foreach (Quest q in World.All<Quest>())
            {
                if (q == null || q.HasBeenDiscarded || q.State != QuestState.Active) continue;
                foreach (Objective o in q.ActiveObjectives)
                {
                    if (o == null || o.HasBeenDiscarded || InOtherRegion(o)) continue;
                    foreach (MapMarker m in o.Elements<MapMarker>())
                    {
                        if (!IsHere(m, hovered, near2)) continue;
                        hereObjectives.Add(o);
                        if (!quests.Contains(q)) quests.Add(q);
                        break;
                    }
                }
            }
            if (quests.Count == 0) return null;

            int title = Mathf.RoundToInt(23f * Screen.height / 1080f * Plugin.TextScale.Value);
            var sb = new StringBuilder();
            foreach (Quest q in quests)
            {
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append("<size=").Append(title).Append("><b><color=#E8C27A>")
                  .Append(Clean(q.DisplayName ?? "")).Append("</color></b></size>");
                foreach (Objective o in q.ActiveObjectives)
                {
                    bool here = hereObjectives.Contains(o);
                    if (!here && !Plugin.ShowAllObjectives.Value) continue;
                    string desc = o.GetQuestLogDescription();
                    if (string.IsNullOrEmpty(desc)) continue;
                    sb.Append('\n').Append(here ? "<color=#FFFFFF>► " : "<color=#B4AEA4>•  ")
                      .Append(Clean(desc)).Append("</color>");
                }
            }
            return sb.ToString();
        }
    }

    [HarmonyPatch(typeof(MapSceneUI), "PointingTo")]
    internal static class PointingPatch
    {
        private static void Prefix(MapSceneUI __instance) => Plugin.SceneUI = __instance;
    }

    [HarmonyPatch(typeof(VCMapTooltip), "UpdateTooltip")]
    internal static class TooltipPatch
    {
        private static readonly MethodInfo HideM = AccessTools.Method(typeof(VCMapTooltip), "Hide");
        private static bool _warned;

        private static void Postfix(VCMapTooltip __instance, MapMarker marker)
        {
            Plugin.GameTooltip = __instance;
            Plugin.Clear();
            if (!Plugin.Enabled.Value || marker == null) return;
            try
            {
                string text = Quests.Build(marker);
                if (string.IsNullOrEmpty(text)) return; // not a quest marker: game's own tooltip stays
                Plugin.Text = text;
                Plugin.Marker = marker;
                HideM.Invoke(__instance, null);
            }
            catch (Exception e)
            {
                if (!_warned) { _warned = true; Plugin.Log.LogWarning("Could not build tooltip: " + e); }
            }
        }
    }

    /// Quest objective markers are placed in the coordinates of the scene the player is in, but the
    /// game reports them as belonging to every map tab, so they float off-map on other regions' tabs.
    [HarmonyPatch(typeof(MapMarker), "IsFromScene")]
    internal static class SceneTabPatch
    {
        private static bool _warned;

        private static void Postfix(MapMarker __instance, SceneReference scene, ref bool __result)
        {
            if (!__result || !Plugin.HideOtherRegions.Value) return;
            try
            {
                if (!(__instance.GenericParentModel is Objective)) return;
                var ss = World.Services.Get<SceneService>();
                if (ss == null || scene == null) return;
                SceneReference active = ss.ActiveSceneRef;
                if (active == null || !active.IsSet) return;
                if (scene == active || scene == ss.MainSceneRef) return;
                __result = false;
            }
            catch (Exception e)
            {
                if (!_warned) { _warned = true; Plugin.Log.LogWarning("Map tab filter failed: " + e); }
            }
        }
    }

    /// Removes map markers of objectives whose targets are all in another open-world region.
    [HarmonyPatch(typeof(Objective), "UpdateMapMarkers")]
    internal static class RegionFilterPatch
    {
        private static bool _warned;

        private static void Postfix(Objective __instance)
        {
            try
            {
                if (__instance.HasBeenDiscarded || !Quests.InOtherRegion(__instance)) return;
                var markers = new List<MapMarker>();
                foreach (MapMarker m in __instance.Elements<MapMarker>()) markers.Add(m);
                foreach (MapMarker m in markers) m.Discard();
            }
            catch (Exception e)
            {
                if (!_warned) { _warned = true; Plugin.Log.LogWarning("Region filter failed: " + e); }
            }
        }
    }
}
