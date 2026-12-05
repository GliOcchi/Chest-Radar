using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using RoR2;
using RoR2.UI;
using UnityEngine;

namespace ChestRadar;

[BepInPlugin("ivan.ChestRadar", "ChestRadar", "1.3.3")]
public class ChestRadarPlugin : BaseUnityPlugin
{
    private enum Category
    {
        Chest,
        Shrine,
        Printer,
        Drone,
        Shop,
        Lunar,
        Teleporter,
        Portal,
        Other
    }

    private class Target
    {
        public GameObject gameObject;

        public PurchaseInteraction purchase;

        public BarrelInteraction barrel;

        public GenericInteraction generic;

        public Category category;

        public string label;

        public Renderer[] renderers;
        public ChestBehavior chest;
        public bool isQualityChest;
        public SpriteRenderer iconRenderer;
        public int scanId;
        public readonly LabelTextCache textCache = new LabelTextCache();
    }

    public const string GUID = "ivan.ChestRadar";

    public const string NAME = "ChestRadar";

    public const string VERSION = "1.3.3";

    private const float ScanInterval = 0.5f;

    private const string IndicatorPrefabPath = "Prefabs/PositionIndicators/PoiPositionIndicator";

    private readonly Dictionary<GameObject, PositionIndicator> indicators = new Dictionary<GameObject, PositionIndicator>();

    private GameObject indicatorPrefab;

    private bool prefabRequested;

    private float stageStartTime = -999f;

    private ConfigEntry<bool> markersOn;

    private ConfigEntry<KeyboardShortcut> toggleKey;

    private ConfigEntry<float> maxDistance;

    private ConfigEntry<bool> useGameIcons;

    private ConfigEntry<bool> showText;

    private ConfigEntry<bool> showNames;

    private ConfigEntry<bool> showDistance;

    private ConfigEntry<bool> showCost;

    private ConfigEntry<int> fontSize;

    private ConfigEntry<float> markerSize;

    private ConfigEntry<bool> outlineHighlight;

    private ConfigEntry<bool> showBarrels;
    private ConfigEntry<Color> qualityChestColor;

    private readonly Dictionary<Category, ConfigEntry<bool>> showCategory = new Dictionary<Category, ConfigEntry<bool>>();

    private readonly Dictionary<Category, ConfigEntry<Color>> categoryColor = new Dictionary<Category, ConfigEntry<Color>>();

    private readonly List<Target> targets = new List<Target>();

    private float nextScan;
    private int scanId;
    private readonly Dictionary<GameObject, Target> targetCache = new Dictionary<GameObject, Target>();
    private readonly HashSet<GameObject> visibleTargets = new HashSet<GameObject>();
    private readonly List<GameObject> removalBuffer = new List<GameObject>();

    private bool gameIconsBroken;

    private GUIStyle labelStyle;

    private GUIStyle shadowStyle;

    private void Awake()
    {
        markersOn = base.Config.Bind("General", "Enabled", defaultValue: true, "Show markers. F7 (or ToggleKey) flips this in game.");
        toggleKey = base.Config.Bind("General", "ToggleKey", new KeyboardShortcut(KeyCode.F7), "Key that shows/hides the markers.");
        maxDistance = base.Config.Bind("General", "MaxDistance", 0f, "Only mark things closer than this many meters. 0 = whole map.");
        useGameIcons = base.Config.Bind("Display", "UseGameIcons", defaultValue: true, "Use the same icons as the Radar Scanner (seen through walls). If false, a colored square is drawn instead.");
        showText = base.Config.Bind("Display", "ShowText", defaultValue: true, "Show a text label under each icon.");
        showNames = base.Config.Bind("Display", "ShowNames", defaultValue: true, "Include the name in the label.");
        showDistance = base.Config.Bind("Display", "ShowDistance", defaultValue: true, "Include the distance in meters in the label.");
        showCost = base.Config.Bind("Display", "ShowCost", defaultValue: true, "Include the gold price in the label.");
        fontSize = base.Config.Bind("Display", "FontSize", 13, "Text size of the labels.");
        markerSize = base.Config.Bind("Display", "SquareSize", 10f, "Size of the square when UseGameIcons is false.");
        outlineHighlight = base.Config.Bind("Display", "Outline", defaultValue: true, "Draw the game's outline (same as when you ping something) around each marked object, in its category color, through walls.");
        BindCategory(Category.Chest, "chests (normal, large, legendary, category, cloaked, lockboxes, equipment barrels)", new Color(1f, 0.85f, 0.2f));
        BindCategory(Category.Shrine, "shrines", new Color(0.4f, 0.8f, 1f));
        BindCategory(Category.Printer, "3D printers", new Color(1f, 0.55f, 0.1f));
        BindCategory(Category.Drone, "broken drones and turrets", new Color(0.5f, 1f, 0.5f));
        BindCategory(Category.Shop, "multishop terminals", Color.white);
        BindCategory(Category.Lunar, "lunar pods and Newt altars", new Color(0.55f, 0.6f, 1f));
        BindCategory(Category.Teleporter, "the teleporter", new Color(1f, 0.3f, 0.3f));
        BindCategory(Category.Portal, "portals (shop, gold, celestial, void...)", new Color(0.3f, 1f, 1f));
        BindCategory(Category.Other, "other paid interactables", new Color(0.8f, 0.8f, 0.8f));
        showBarrels = base.Config.Bind("Categories", "MoneyBarrels", defaultValue: false, "Also mark money barrels (free, and there are many).");
        qualityChestColor = Config.Bind("Colors", "QualityChest", new Color(0.2f, 0.95f, 1f), "Marker color for chests using the Quality mod loot table.");
        Stage.onStageStartGlobal += OnStageStart;
        OutlineHighlight.onPreRenderOutlineHighlight = (Action<OutlineHighlight>)Delegate.Combine(OutlineHighlight.onPreRenderOutlineHighlight, new Action<OutlineHighlight>(OnPreRenderOutline));
    }

    private void OnStageStart(Stage stage)
    {
        targets.Clear();
        targetCache.Clear();
        ClearIndicators();
        stageStartTime = Time.unscaledTime;
        nextScan = Time.unscaledTime + 1f;
    }

    private void BindCategory(Category c, string description, Color color)
    {
        showCategory[c] = base.Config.Bind("Categories", c.ToString(), defaultValue: true, "Mark " + description + ".");
        categoryColor[c] = base.Config.Bind("Colors", c.ToString(), color, "Label color for " + description + ".");
    }

    private void Update()
    {
        if (toggleKey.Value.IsDown())
        {
            markersOn.Value = !markersOn.Value;
            if (!markersOn.Value)
            {
                ClearIndicators();
            }
            nextScan = 0f;
        }
        if (!markersOn.Value || (UnityEngine.Object)(object)Run.instance == null)
        {
            if (targets.Count > 0 || indicators.Count > 0)
            {
                targets.Clear();
                targetCache.Clear();
                ClearIndicators();
            }
        }
        else if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + ScanInterval;
            Scan();
            Reveal();
        }
    }

    private void OnDestroy()
    {
        Stage.onStageStartGlobal -= OnStageStart;
        OutlineHighlight.onPreRenderOutlineHighlight = (Action<OutlineHighlight>)Delegate.Remove(OutlineHighlight.onPreRenderOutlineHighlight, new Action<OutlineHighlight>(OnPreRenderOutline));
        ClearIndicators();
    }

    private void Scan()
    {
        targets.Clear();
        ++scanId;
        // Use the game's maintained active-instance registries, as the native scanner does.
        var array = InstanceTracker.GetInstancesList<PurchaseInteraction>();
        foreach (PurchaseInteraction purchaseInteraction in array)
        {
            if ((bool)(UnityEngine.Object)(object)purchaseInteraction && purchaseInteraction.available)
            {
                Add(((Component)(object)purchaseInteraction).gameObject, Classify(((Component)(object)purchaseInteraction).gameObject.name), purchaseInteraction.GetDisplayName(), purchaseInteraction);
            }
        }
        if (showBarrels.Value)
        {
            var array2 = InstanceTracker.GetInstancesList<BarrelInteraction>();
            foreach (BarrelInteraction barrelInteraction in array2)
            {
                if ((bool)(UnityEngine.Object)(object)barrelInteraction && !barrelInteraction.Networkopened)
                {
                    Add(((Component)(object)barrelInteraction).gameObject, Category.Other, Language.GetString(barrelInteraction.displayNameToken), null, barrelInteraction);
                }
            }
        }
        TeleporterInteraction instance = TeleporterInteraction.instance;
        if ((bool)(UnityEngine.Object)(object)instance && !instance.isCharged)
        {
            Add(((Component)(object)instance).gameObject, Category.Teleporter, NameOf(((Component)(object)instance).gameObject, "Teleporter"));
        }
        var array3 = InstanceTracker.GetInstancesList<SceneExitController>();
        foreach (SceneExitController sceneExitController in array3)
        {
            if ((bool)sceneExitController && !(UnityEngine.Object)(object)sceneExitController.GetComponent<TeleporterInteraction>())
            {
                GenericInteraction component = sceneExitController.GetComponent<GenericInteraction>();
                if (!(UnityEngine.Object)(object)component || component.interactability != Interactability.Disabled)
                {
                    Add(sceneExitController.gameObject, Category.Portal, NameOf(sceneExitController.gameObject, "Portal"), null, null, component);
                }
            }
        }
        removalBuffer.Clear();
        foreach (var pair in targetCache)
            if (!pair.Key || pair.Value.scanId != scanId) removalBuffer.Add(pair.Key);
        foreach (var go in removalBuffer) targetCache.Remove(go);
        removalBuffer.Clear();
    }

    private void Add(GameObject go, Category cat, string label, PurchaseInteraction purchase = null, BarrelInteraction barrel = null, GenericInteraction generic = null)
    {
        if (!showCategory[cat].Value) return;
        if (!targetCache.TryGetValue(go, out var target))
        {
            target = new Target { gameObject = go, chest = cat == Category.Chest ? go.GetComponent<ChestBehavior>() : null };
            targetCache.Add(go, target);
        }
        // A GameObject can have both a purchase and a scene exit; retain original entries.
        if (target.scanId == scanId)
            target = new Target { gameObject = go, chest = cat == Category.Chest ? go.GetComponent<ChestBehavior>() : null };
        target.scanId = scanId;
        target.category = cat;
        target.isQualityChest = cat == Category.Chest && target.chest && QualityChestDetection.IsQualityDropTable(target.chest.dropTable);
        target.label = label;
        target.purchase = purchase;
        target.barrel = barrel;
        target.generic = generic;
        if (outlineHighlight.Value && target.renderers == null)
            target.renderers = FindRenderers(go);
        targets.Add(target);
    }

    private Color GetTargetColor(Target target)
    {
        return target.isQualityChest ? qualityChestColor.Value : categoryColor[target.category].Value;
    }

    private static string NameOf(GameObject go, string fallback)
    {
        string text = go.GetComponent<IDisplayNameProvider>()?.GetDisplayName();
        if (!string.IsNullOrEmpty(text))
        {
            return text;
        }
        return fallback;
    }

    private static Category Classify(string objectName)
    {
        string text = objectName;
        if (text.IndexOf("lunarchest", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("newtstatue", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return Category.Lunar;
        }
        if (text.IndexOf("shrine", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return Category.Shrine;
        }
        if (text.IndexOf("duplicator", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return Category.Printer;
        }
        if (text.IndexOf("drone", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("turret", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return Category.Drone;
        }
        if (text.IndexOf("multishop", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("shopterminal", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return Category.Shop;
        }
        if (text.IndexOf("chest", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("lockbox", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("barrel", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return Category.Chest;
        }
        return Category.Other;
    }

    private bool StillValid(Target t)
    {
        if (!t.gameObject)
        {
            return false;
        }
        if ((bool)(UnityEngine.Object)(object)t.purchase && !t.purchase.available)
        {
            return false;
        }
        if ((bool)(UnityEngine.Object)(object)t.barrel && t.barrel.Networkopened)
        {
            return false;
        }
        if ((bool)(UnityEngine.Object)(object)t.generic && t.generic.interactability == Interactability.Disabled)
        {
            return false;
        }
        return true;
    }

    private bool InRange(Camera cam, Vector3 pos, out float dist)
    {
        dist = (cam ? Vector3.Distance(cam.transform.position, pos) : 0f);
        if (!(maxDistance.Value <= 0f))
        {
            return dist <= maxDistance.Value;
        }
        return true;
    }

    private bool InMarkerRange(Camera camera, Vector3 position)
    {
        float limit = maxDistance.Value;
        return limit <= 0f || (camera ? (camera.transform.position - position).sqrMagnitude : 0f) <= limit * limit;
    }

    private void Reveal()
    {
        if (!useGameIcons.Value || gameIconsBroken)
        {
            ClearIndicators();
        }
        else if (!indicatorPrefab)
        {
            if (!prefabRequested)
            {
                prefabRequested = true;
                LegacyResourcesAPI.LoadAsyncCallback("Prefabs/PositionIndicators/PoiPositionIndicator", delegate(GameObject p)
                {
                    indicatorPrefab = p;
                });
            }
        }
        else
        {
            if ((UnityEngine.Object)(object)Stage.instance == null || Time.unscaledTime - stageStartTime < 1f)
            {
                return;
            }
            Camera camera = GetCamera();
            var hashSet = visibleTargets;
            hashSet.Clear();
            try
            {
                foreach (Target target in targets)
                {
                    if (!StillValid(target) || !InMarkerRange(camera, target.gameObject.transform.position))
                    {
                        continue;
                    }
                    hashSet.Add(target.gameObject);
                    if (!indicators.TryGetValue(target.gameObject, out var value) || !value)
                    {
                        PositionIndicator component = UnityEngine.Object.Instantiate(indicatorPrefab, target.gameObject.transform.position, target.gameObject.transform.rotation).GetComponent<PositionIndicator>();
                        component.targetTransform = target.gameObject.transform;
                        SpriteRenderer spriteRenderer = (component.insideViewObject ? component.insideViewObject.GetComponent<SpriteRenderer>() : null);
                        if ((bool)spriteRenderer)
                        {
                            spriteRenderer.sprite = PingIndicator.GetInteractableIcon(target.gameObject);
                        }
                        indicators[target.gameObject] = component;
                    }
                    if (target.category == Category.Chest && indicators.TryGetValue(target.gameObject, out var icon) && icon)
                    {
                        if (!target.iconRenderer && icon.insideViewObject)
                            target.iconRenderer = icon.insideViewObject.GetComponent<SpriteRenderer>();
                        if (target.iconRenderer) target.iconRenderer.color = GetTargetColor(target);
                    }
                }
            }
            catch (Exception ex)
            {
                gameIconsBroken = true;
                base.Logger.LogWarning("Game icons failed, falling back to squares: " + ex);
                ClearIndicators();
                return;
            }
            var list = removalBuffer;
            list.Clear();
            foreach (KeyValuePair<GameObject, PositionIndicator> indicator in indicators)
            {
                if (!indicator.Key || !hashSet.Contains(indicator.Key) || !indicator.Value)
                {
                    list.Add(indicator.Key);
                }
            }
            foreach (GameObject item in list)
            {
                if (indicators.TryGetValue(item, out var value2) && (bool)value2)
                {
                    UnityEngine.Object.Destroy(value2.gameObject);
                }
                indicators.Remove(item);
            }
            list.Clear();
            hashSet.Clear();
        }
    }

    private void ClearIndicators()
    {
        foreach (KeyValuePair<GameObject, PositionIndicator> indicator in indicators)
        {
            if ((bool)indicator.Value)
            {
                UnityEngine.Object.Destroy(indicator.Value.gameObject);
            }
        }
        indicators.Clear();
        visibleTargets.Clear();
        removalBuffer.Clear();
    }

    private static Renderer[] FindRenderers(GameObject go)
    {
        Highlight component = go.GetComponent<Highlight>();
        if ((bool)component && (bool)component.targetRenderer)
        {
            return new Renderer[1] { component.targetRenderer };
        }
        List<Renderer> list = new List<Renderer>();
        Renderer[] componentsInChildren = go.GetComponentsInChildren<Renderer>();
        foreach (Renderer renderer in componentsInChildren)
        {
            if (renderer is MeshRenderer || renderer is SkinnedMeshRenderer)
            {
                list.Add(renderer);
            }
        }
        return list.ToArray();
    }

    private void OnPreRenderOutline(OutlineHighlight outline)
    {
        if (!outlineHighlight.Value || !markersOn.Value || targets.Count == 0)
        {
            return;
        }
        try
        {
            Camera camera = GetCamera();
            foreach (Target target in targets)
            {
                if (target.renderers == null || !StillValid(target) || !InMarkerRange(camera, target.gameObject.transform.position))
                {
                    continue;
                }
                Color value = GetTargetColor(target);
                Renderer[] renderers = target.renderers;
                foreach (Renderer renderer in renderers)
                {
                    if ((bool)renderer && renderer.gameObject.activeInHierarchy)
                    {
                        outline.AddHighlight(renderer, value);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            outlineHighlight.Value = false;
            base.Logger.LogWarning("Outline failed, turning it off: " + ex);
        }
    }

    private static Camera GetCamera()
    {
        foreach (CameraRigController readOnlyInstances in CameraRigController.readOnlyInstancesList)
        {
            if ((bool)readOnlyInstances && readOnlyInstances.localUserViewer != null && (bool)readOnlyInstances.sceneCam)
            {
                return readOnlyInstances.sceneCam;
            }
        }
        return Camera.main;
    }

    private void OnGUI()
    {
        if (!markersOn.Value || targets.Count == 0 || Event.current.type != EventType.Repaint)
        {
            return;
        }
        bool flag = !useGameIcons.Value || gameIconsBroken || !indicatorPrefab;
        if (!flag && !showText.Value)
        {
            return;
        }
        Camera camera = GetCamera();
        if (!camera)
        {
            return;
        }
        if (labelStyle == null || labelStyle.fontSize != fontSize.Value)
        {
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize.Value,
                richText = false,
                alignment = TextAnchor.UpperCenter,
                fontStyle = FontStyle.Bold
            };
            shadowStyle = new GUIStyle(labelStyle);
            shadowStyle.normal.textColor = Color.black;
        }
        float value = markerSize.Value;
        foreach (Target target in targets)
        {
            if (!StillValid(target))
            {
                continue;
            }
            Vector3 vector = target.gameObject.transform.position + Vector3.up * 1.5f;
            if (!InRange(camera, vector, out var dist))
            {
                continue;
            }
            Vector3 vector2 = camera.WorldToScreenPoint(vector);
            if (vector2.z <= 0f)
            {
                continue;
            }
            float x = vector2.x;
            float num = (float)Screen.height - vector2.y;
            Color value2 = GetTargetColor(target);
            if (flag)
            {
                Color color = GUI.color;
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(x - value / 2f - 1f, num - value / 2f - 1f, value + 2f, value + 2f), Texture2D.whiteTexture);
                GUI.color = value2;
                GUI.DrawTexture(new Rect(x - value / 2f, num - value / 2f, value, value), Texture2D.whiteTexture);
                GUI.color = color;
            }
            if (showText.Value)
            {
                string text = BuildText(target, dist);
                if (!string.IsNullOrEmpty(text))
                {
                    float num2 = (flag ? (value / 2f + 2f) : 20f);
                    Rect position = new Rect(x - 150f, num + num2, 300f, (float)fontSize.Value * 3f);
                    GUI.Label(new Rect(position.x + 1f, position.y + 1f, position.width, position.height), text, shadowStyle);
                    labelStyle.normal.textColor = value2;
                    GUI.Label(position, text, labelStyle);
                }
            }
        }
    }

    private string BuildText(Target t, float dist)
    {
        int cost = showCost.Value && t.purchase && t.purchase.cost > 0 && t.purchase.costType == CostTypeIndex.Money ? t.purchase.cost : 0;
        return t.textCache.Get(showNames.Value ? t.label : "", cost, showDistance.Value, showDistance.Value ? Mathf.RoundToInt(dist) : 0, showNames.Value && t.isQualityChest);
    }
}
