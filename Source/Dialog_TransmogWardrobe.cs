using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace TransmogWardrobe;

/// <summary>
/// 幻化外观的选择窗口：按层级和身体部位浏览这个殖民者能穿的服装，点选即时生效。
/// 界面移植自 Choose Your Outfit（作者 OELS，CC BY-NC-SA 4.0）的 Dialog_ManageApparelPoliciesEx，
/// 去掉了着装策略相关的界面与逻辑，数据源改为 Transmog 的幻化条目。
/// </summary>
[StaticConstructorOnStartup]
internal sealed class Dialog_TransmogWardrobe : Window
{
    private const float ListColumnWidth = 300f;
    private const float PreviewColumnWidth = 290f;
    private const float BodyColumnWidth = 390f;
    private const float ColumnGap = 12f;
    private const float HeaderHeight = 32f;
    private const float PreviewHeight = 270f;
    private const float SelectedRowHeight = 28f;
    private const float ConflictLabelWidth = 48f;
    private const float WindowHeight = 720f;
    private const string CyoModId = "oels.chooseyouroutfit";
    private const string BodyTextureRoot = "ChooseYourOutfit/Body";

    private static readonly Dictionary<Gender, XDocument> SVGs = [];
    private static readonly Dictionary<Gender, Dictionary<string, List<List<Vector2>>>> Colliders = [];
    private static readonly Dictionary<(Gender, string), Texture2D> unfilledParts = [];
    private static readonly Dictionary<(Gender, string), Texture2D> filledParts = [];
    private static readonly Texture2D PaintTex = ContentFinder<Texture2D>.Get("UI/Designators/Paint_Top");
    private static readonly ThingDef outfitStand = DefDatabase<ThingDef>.GetNamedSilentFail("Building_OutfitStand");
    private static readonly ThingDef kidOutfitStand = DefDatabase<ThingDef>.GetNamedSilentFail("Building_KidOutfitStand");

    private readonly Pawn pawn;
    private readonly TransmogSet transmog;
    private readonly Map map;
    private readonly PawnRenderTree selPawnRenderTree;
    private readonly List<ApparelLayerDef> OrderedLayerDefs;
    private readonly Dictionary<string, (BodyPartRecord part, List<BodyPartGroupDef> groups)> existParts = [];
    private readonly Dictionary<string, Vector2[][]> buttonColliders = [];
    private readonly Dictionary<ThingDef, List<ThingDef>> cantWearTogether = [];
    private readonly Dictionary<ThingDef, int> apparelCounts = [];
    private readonly Dictionary<ApparelLayerDef, List<object>> selectedEntryListToShow = [];
    private readonly HashSet<ThingDef> allApparels = [];
    private readonly HashSet<ThingDef> selectedDefs = [];
    private readonly List<ApparelLayerDef> layerListToShow = [];
    private readonly List<KeyValuePair<bool, ThingDef>> apparelListToShow = [];

    // 渲染补丁在生成预览肖像时读取这个列表，把渲染流程里枚举的服装换成幻化条目
    internal readonly List<Apparel> preApparelsApparel = [];
    private bool inDialogPortraitRequest;
    private static Dialog_TransmogWardrobe activePicker;

    private Rect svgViewBox;
    private Vector2 layersScrollPosition;
    private Vector2 apparelsScrollPosition;
    private Vector2 listScrollPosition;
    private Rot4 pawnPreviewRot = Rot4.South;
    private ThingDef mouseOvered;
    private object mouseOveredEntry;
    private List<BodyPartGroupDef> highlightedGroups;
    private string searchFilter = "";
    private bool bodyDiagramShown;
    private bool layerListingRequest;
    private bool apparelListingRequest;
    private bool selectedEntryListingRequest;

    public HashSet<ApparelLayerDef> SelectedLayers { get; private set; } = [];

    public List<BodyPartGroupDef> SelectedBodypartGroups { get; set; }

    private Gender DrawGender => pawn.gender is Gender.Male or Gender.Female ? pawn.gender : Gender.None;

    static Dialog_TransmogWardrobe()
    {
        try
        {
            LoadBodyAssets();
        }
        catch (Exception e)
        {
            Colliders.Clear();
            Log.Error($"[TransmogWardrobe] 加载人体线稿素材失败，选择窗口将在没有线稿的情况下工作。{e}");
        }
    }

    // 人体线稿的贴图和轮廓由 CYO 提供，按路径在运行时读取，本 Mod 不复制这些素材
    private static void LoadBodyAssets()
    {
        var cyoRoot = LoadedModManager.RunningMods
            .FirstOrDefault(mod => mod.PackageId.Equals(CyoModId, StringComparison.OrdinalIgnoreCase))?.RootDir;
        if (cyoRoot is null) return;

        foreach (var gender in Enum.GetValues<Gender>())
        {
            var svgPath = Path.Combine(cyoRoot, "ButtonColliders", $"{gender}.svg");
            if (!File.Exists(svgPath)) continue;

            SVGs[gender] = XDocument.Load(svgPath);
            Colliders[gender] = SVGInterpreter.SVGToPolygons(SVGs[gender]);
            foreach (var id in Colliders[gender].Keys)
            {
                unfilledParts[(gender, id)] = ContentFinder<Texture2D>.Get($"{BodyTextureRoot}/{gender}/Unfilled/{id}");
                filledParts[(gender, id)] = ContentFinder<Texture2D>.Get($"{BodyTextureRoot}/{gender}/Filled/{id}");
            }
        }
    }

    public Dialog_TransmogWardrobe(Pawn pawn, TransmogSet transmog)
    {
        this.pawn = pawn;
        this.transmog = transmog;
        map = pawn.MapHeld ?? Find.CurrentMap;
        doCloseX = true;
        draggable = true;
        absorbInputAroundWindow = true;
        closeOnCancel = true;
        forceCatchAcceptAndCancelEventEvenIfUnfocused = true;
        OrderedLayerDefs = [.. DefDatabase<ApparelLayerDef>.AllDefs.OrderByDescending(l => l.drawOrder)];
        SelectedLayers.AddRange(OrderedLayerDefs);
        selPawnRenderTree = new PawnRenderTree(pawn);
        InitializeByPawn();
        activePicker = this;
    }

    /// <summary>渲染补丁在生成肖像时调用：返回正在请求预览的窗口，没有则为 null。桥接保证同一时间只有一个选择窗口。</summary>
    public static Dialog_TransmogWardrobe PreviewSource() =>
        activePicker is { inDialogPortraitRequest: true } ? activePicker : null;

    private float WindowWidth =>
        Margin * 2f + ListColumnWidth + ColumnGap + PreviewColumnWidth + (bodyDiagramShown ? ColumnGap + BodyColumnWidth : 0f);

    public override Vector2 InitialSize => new(
        Mathf.Min(WindowWidth, UI.screenWidth - 80f),
        Mathf.Min(WindowHeight, UI.screenHeight - 80f));

    public override void DoWindowContents(Rect inRect)
    {
        Text.Font = GameFont.Small;
        RefreshSelection();

        if (layerListingRequest) ListingLayerToShow();
        if (apparelListingRequest) ListingApparelToShow();
        if (selectedEntryListingRequest) ListingSelectedEntryToShow();
        layerListingRequest = apparelListingRequest = selectedEntryListingRequest = false;

        Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, HeaderHeight), "TransmogWardrobe.Title".Translate(pawn.LabelShortCap));
        var contentRect = new Rect(inRect.x, inRect.y + HeaderHeight, inRect.width, inRect.height - HeaderHeight);

        var listRect = contentRect.LeftPartPixels(ListColumnWidth);
        DrawSearchField(listRect.TopPartPixels(34f));

        var layersHeight = layerListToShow.Count == 0
            ? Text.LineHeight * 2f
            : Math.Min(Text.LineHeight + Text.LineHeight * layerListToShow.Count, 240f);
        var layersRect = new Rect(listRect.x, listRect.y + 34f, listRect.width, layersHeight);
        if (layerListToShow.Count == 0) Widgets.Label(layersRect, "TransmogWardrobe.NoApparels".Translate());
        else DoLayerList(layersRect);

        DoApparelList(new Rect(listRect.x, layersRect.yMax + ColumnGap, listRect.width, listRect.yMax - layersRect.yMax - ColumnGap));

        var previewRect = new Rect(listRect.xMax + ColumnGap, contentRect.y, PreviewColumnWidth, PreviewHeight);
        DoOutfitPreview(previewRect);
        DoSelectedEntryList(new Rect(previewRect.x, previewRect.yMax + ColumnGap, previewRect.width,
            contentRect.yMax - previewRect.yMax - ColumnGap));

        if (bodyDiagramShown) DoBodyDiagram(GetBodyRect(inRect));

        // 浮窗被点掉的那一帧，不让同一帧的点击再落到下面的控件上
        if (Find.UIRoot.windows.IsOpen<FloatMenu>() && Event.current is { type: EventType.mouseDown, button: 0 })
            Event.current.Use();
    }

    public override void PostClose()
    {
        base.PostClose();
        if (activePicker == this) activePicker = null;
        PortraitsCache.SetDirty(pawn);
    }

    private Rect InitialContentRect()
    {
        var size = InitialSize - new Vector2(Margin * 2f, Margin * 2f);
        return new Rect(0f, 0f, size.x, size.y);
    }

    private Rect GetBodyRect(Rect inRect)
    {
        var x = inRect.x + ListColumnWidth + ColumnGap + PreviewColumnWidth + ColumnGap;
        return new Rect(x, inRect.y + HeaderHeight, inRect.xMax - x, inRect.yMax - inRect.y - HeaderHeight);
    }

    private void InitializeByPawn()
    {
        allApparels.AddRange(DefDatabase<ThingDef>.AllDefs
            .Where(d => d.IsApparel)
            .Where(a => a.apparel.PawnCanWear(pawn, TransmogApi.IgnoreGender)));

        var freeColonists = map?.mapPawns.FreeColonists;
        var outfitStands = outfitStand is not null ? map?.listerThings.ThingsOfDef(outfitStand) : null;
        var kidOutfitStands = kidOutfitStand is not null ? map?.listerThings.ThingsOfDef(kidOutfitStand) : null;
        foreach (var apparel in allApparels)
        {
            cantWearTogether[apparel] = [.. allApparels.Where(a => !ApparelUtility.CanWearTogether(apparel, a, pawn.RaceProps.body))];
            if (map is null) continue;

            // 地图上的数量：仓库里的、殖民者身上的和时装架上的
            apparelCounts[apparel] = map.listerThings.ThingsOfDef(apparel).CountAllowNull()
                                     + (freeColonists?.Sum(colonist => colonist.apparel.WornApparel.Count(worn => worn.def == apparel)) ?? 0)
                                     + (outfitStands?.Sum(stand => stand is Building_OutfitStand holder ? holder.HeldItems.Count(item => item.def == apparel) : 0) ?? 0)
                                     + (kidOutfitStands?.Sum(stand => stand is Building_OutfitStand holder ? holder.HeldItems.Count(item => item.def == apparel) : 0) ?? 0);
        }

        if (Colliders.TryGetValue(DrawGender, out var colliders))
        {
            foreach (var id in colliders.Keys) buttonColliders[id] = [];
            GetExistPartsAndButtons();
        }

        // 身体上没有一处能和线稿对上的部位（例如身体结构特殊的种族）时不显示人体面板，窗口随之收窄
        bodyDiagramShown = existParts.Count > 0;
        if (bodyDiagramShown)
        {
            var bodyRect = GetBodyRect(InitialContentRect());
            svgViewBox = SVGInterpreter.GetViewBox(SVGs[DrawGender]);
            var scale = Math.Min(bodyRect.height / svgViewBox.height, bodyRect.width / svgViewBox.width);
            // 把线稿缩放并居中到人体面板里
            Vector2 offset = new((bodyRect.width - svgViewBox.width * scale) / 2f - svgViewBox.x,
                bodyRect.height / 2f - svgViewBox.height / 2f * scale - svgViewBox.y);
            foreach (var pair in colliders)
            {
                buttonColliders[pair.Key] = [.. pair.Value.Select(polygon => polygon.Select(point => point * scale + offset).ToArray())];
            }
        }

        layerListingRequest = true;
    }

    private void GetExistPartsAndButtons()
    {
        var hediffSet = pawn.health.hediffSet;
        var parts = pawn.def.race.body.AllParts.Where(part => !hediffSet.PartIsMissing(part)).ToList();
        existParts.Clear();
        foreach (var id in buttonColliders.Keys)
        {
            // 轮廓的 id 对应身体部位的自定义名（空格换成下划线）或 defName
            var part = parts.FirstOrDefault(p => id.EqualsIgnoreCase(p.untranslatedCustomLabel?.Replace(" ", "_")) || id.EqualsIgnoreCase(p.def.defName));
            if (part is null) continue;

            var groups = part.groups
                .Concat(DefDatabase<BodyPartGroupDef>.AllDefs.Where(group => part.Label.Replace(" ", "").EqualsIgnoreCase(group.defName)))
                .ToList();
            existParts[id] = (part, groups);
        }
    }

    /// <summary>幻化条目在别处（编辑窗）也可能被改动，每帧先同步一次已选集合和预览用的衣物。</summary>
    private void RefreshSelection()
    {
        selectedDefs.Clear();
        var apparels = new List<Apparel>(transmog.Count);
        foreach (var entry in transmog.EntrySnapshot())
        {
            var def = transmog.DefOf(entry);
            if (def is not null) selectedDefs.Add(def);

            var apparel = transmog.ApparelOf(entry);
            if (apparel is not null) apparels.Add(apparel);
        }

        // 条目的颜色或风格被改过之后，它缓存的衣物对象会换成新的，据此判断预览是否需要重建
        if (apparels.SequenceEqual(preApparelsApparel)) return;

        preApparelsApparel.Clear();
        preApparelsApparel.AddRange(apparels);
        selPawnRenderTree.rootNode = null;
        PortraitsCache.SetDirty(pawn);
    }

    private void RequestListRefresh()
    {
        apparelListingRequest = true;
        selectedEntryListingRequest = true;
    }

    private void RunSafely(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Log.Error($"[TransmogWardrobe] 修改幻化外观失败。{e}");
        }
    }

    private void SelectApparel(ThingDef apparel)
    {
        RunSafely(() => transmog.Toggle(apparel));
        RequestListRefresh();
    }

    private bool Conflicts(ThingDef a, ThingDef b)
    {
        if (a is null || b is null || a == b) return false;

        return cantWearTogether.TryGetValue(a, out var list)
            ? list.Contains(b)
            : !ApparelUtility.CanWearTogether(a, b, pawn.RaceProps.body);
    }

    private bool ConflictsWithSelection(ThingDef apparel) => selectedDefs.Any(selected => Conflicts(apparel, selected));

    private bool HasConflict(object entry)
    {
        var def = transmog.DefOf(entry);
        return transmog.EntrySnapshot().Any(other => other != entry && Conflicts(def, transmog.DefOf(other)));
    }

    private bool IsInStorage(ThingDef apparel) => map is not null && map.listerThings.ThingsOfDef(apparel).Any(thing => thing.IsInAnyStorage());

    private bool IsWearableWithSelection(ThingDef apparel) =>
        selectedDefs.Contains(apparel)
        || (selectedDefs.All(selected => !Conflicts(apparel, selected)) && ApparelUtility.HasPartsToWear(pawn, apparel));

    private string CandidateTip(ThingDef apparel, bool wearable)
    {
        var tip = apparel.LabelCap + "\n\n" + apparel.DescriptionDetailed;
        if (wearable) return tip;

        var conflicts = selectedDefs.Where(selected => Conflicts(apparel, selected)).Select(selected => selected.LabelCap).ToList();
        return tip + "\n\n" + (conflicts.Count > 0
            ? "TransmogWardrobe.ConflictsWith".Translate(string.Join(", ", conflicts))
            : "TransmogWardrobe.CannotWear".Translate());
    }

    // 图标与输入框的排布参照原版的 QuickSearchWidget
    private void DrawSearchField(Rect rect)
    {
        const float margin = 4f;
        var iconRect = new Rect(rect.x + margin, rect.y + (rect.height - 18f) / 2f, 18f, 18f);
        GUI.DrawTexture(iconRect, TexButton.Search);
        TooltipHandler.TipRegion(rect, "TransmogWardrobe.Tip.Search".Translate());

        var fieldRect = new Rect(iconRect.xMax + margin, rect.y + (rect.height - 24f) / 2f, rect.xMax - iconRect.xMax - margin, 24f);
        var filter = Widgets.TextField(fieldRect, searchFilter);
        if (filter == searchFilter) return;

        searchFilter = filter;
        apparelListingRequest = true;
    }

    private void DoLayerList(Rect outerRect)
    {
        var viewRect = new Rect(outerRect.x, outerRect.y, outerRect.width, Text.LineHeight + Text.LineHeight * layerListToShow.Count);
        viewRect.width -= GenUI.ScrollBarWidth + 1f;
        var allSelected = layerListToShow.All(SelectedLayers.Contains);

        Widgets.BeginGroup(outerRect);
        var itemRect = new Rect(0f, 0f, outerRect.width, Text.LineHeight);

        Widgets.DrawMenuSection(outerRect.AtZero());
        Widgets.BeginScrollView(outerRect.AtZero(), ref layersScrollPosition, viewRect.AtZero());
        Widgets.Label(new Rect(itemRect.position + new Vector2(5f, 0f), itemRect.size), "TransmogWardrobe.AllLayers".Translate());
        if (allSelected) Widgets.DrawHighlightSelected(itemRect);
        if (Widgets.ButtonInvisible(itemRect))
        {
            SelectedLayers.Clear();
            SelectedLayers.AddRange(OrderedLayerDefs);
            apparelListingRequest = true;
        }

        foreach (var (layerDef, i) in layerListToShow.Select((layer, index) => (layer, index)))
        {
            var curRect = new Rect(itemRect.x, itemRect.y + (i + 1) * itemRect.height, itemRect.width, itemRect.height);
            if (Widgets.ButtonInvisible(curRect))
            {
                if (Event.current.shift)
                {
                    if (!SelectedLayers.Add(layerDef)) SelectedLayers.Remove(layerDef);
                }
                else
                {
                    SelectedLayers.Clear();
                    SelectedLayers.Add(layerDef);
                }

                apparelListingRequest = true;
            }

            if (!allSelected && SelectedLayers.Contains(layerDef)) Widgets.DrawHighlightSelected(curRect);
            if (Mouse.IsOver(curRect)) Widgets.DrawHighlight(curRect);
            Widgets.Label(new Rect(curRect.x + 5f, curRect.y, curRect.width - 10f, curRect.height), layerDef.label.Truncate(curRect.width - 40f));
        }

        Widgets.EndScrollView();
        Widgets.EndGroup();
    }

    private void DoApparelList(Rect outerRect)
    {
        mouseOvered = null;
        Widgets.DrawMenuSection(outerRect);

        var outRect = outerRect;
        var viewRect = outerRect;
        viewRect.height = Text.LineHeight * apparelListToShow.Count;
        Widgets.AdjustRectsForScrollView(outerRect, ref outRect, ref viewRect);
        var itemRect = outerRect;
        itemRect.height = Text.LineHeight;

        Widgets.BeginScrollView(outRect, ref apparelsScrollPosition, viewRect);

        // 只绘制滚动到可见范围内的行
        var fromInclusive = (int)Math.Max(apparelsScrollPosition.y / itemRect.height, 0);
        var toExclusive = (int)Math.Min((apparelsScrollPosition.y + outRect.height) / itemRect.height + 1, apparelListToShow.Count);
        for (var index = fromInclusive; index < toExclusive; index++)
        {
            var apparel = apparelListToShow[index];
            var curItemRect = new Rect(itemRect.x, itemRect.y + index * itemRect.height, itemRect.width, itemRect.height);
            var iconRect = new Rect(curItemRect.x + 3f, curItemRect.y, itemRect.height, itemRect.height);
            var infoButtonRect = new Rect(curItemRect.xMax - itemRect.height - 3f, curItemRect.y, itemRect.height, itemRect.height).ContractedBy(2f);
            var labelRect = new Rect(iconRect.xMax + 2f, curItemRect.y, 0f, itemRect.height)
            {
                xMax = infoButtonRect.xMin - 2f,
            };

            if (!apparel.Key) Widgets.DrawBoxSolid(curItemRect, new Color(0f, 0f, 0f, 0.3f));
            if (selectedDefs.Contains(apparel.Value)) Widgets.DrawHighlightSelected(curItemRect);

            apparelCounts.TryGetValue(apparel.Value, out var count);
            if (count > 0)
            {
                var offset = itemRect.height - 3f;
                labelRect.xMax -= offset;
                var countRect = new Rect(infoButtonRect.xMin - offset, curItemRect.y, itemRect.height, itemRect.height);
                TooltipHandler.TipRegion(countRect, "TransmogWardrobe.Tip.ApparelCount".Translate());
                using (new TextBlock(GameFont.Tiny, TextAnchor.MiddleCenter))
                {
                    Widgets.Label(countRect, count > 99 ? "99+" : count.ToString());
                }
            }

            if (Mouse.IsOver(curItemRect))
            {
                mouseOvered = apparel.Value;
                Widgets.DrawHighlight(curItemRect);
                TooltipHandler.TipRegion(curItemRect, CandidateTip(apparel.Value, apparel.Key));
                if (Event.current is { type: EventType.mouseUp, button: 0 } && !Mouse.IsOver(infoButtonRect))
                {
                    Event.current.Use();
                    SelectApparel(apparel.Value);
                }
            }

            Widgets.DefIcon(iconRect, apparel.Value);
            Widgets.Label(labelRect, apparel.Value.label.Truncate(labelRect.width));
            if (InfoCardButtonWorker(infoButtonRect))
            {
                Find.WindowStack.Add(new Dialog_InfoCard(apparel.Value, GenStuff.DefaultStuffFor(apparel.Value)));
            }
        }

        Widgets.EndScrollView();
    }

    private void ListingApparelToShow()
    {
        apparelListToShow.Clear();
        // 能和当前已选服装一起穿的排在前面，撞层的排在后面
        apparelListToShow.AddRange(allApparels
            .Where(a => SelectedLayers.Intersect(a.apparel.layers).Any())
            .Where(a => a.apparel.bodyPartGroups.Any(g => SelectedBodypartGroups?.Contains(g) ?? true))
            .Where(a => searchFilter.NullOrEmpty() || a.label.IndexOf(searchFilter, StringComparison.InvariantCultureIgnoreCase) >= 0)
            .OrderByDescending(a => a.label)
            .Select(a => (Wearable: IsWearableWithSelection(a), Def: a))
            .OrderByDescending(a => a.Wearable)
            .Select(a => new KeyValuePair<bool, ThingDef>(a.Wearable, a.Def)));
    }

    private void ListingSelectedEntryToShow()
    {
        selectedEntryListToShow.Clear();
        foreach (var layerDef in OrderedLayerDefs) selectedEntryListToShow[layerDef] = [];

        // 按最外层分组，组内保持 Transmog 的列表顺序，因为它就是同层服装的绘制顺序
        foreach (var entry in transmog.EntrySnapshot())
        {
            var layer = transmog.DefOf(entry)?.apparel.LastLayer;
            if (layer is not null && selectedEntryListToShow.TryGetValue(layer, out var list)) list.Add(entry);
        }
    }

    private void ListingLayerToShow()
    {
        layerListToShow.Clear();
        layerListToShow.AddRange(DefDatabase<ApparelLayerDef>.AllDefs.Where(LayerHasApparel).OrderByDescending(l => l.drawOrder));
        ListingApparelToShow();
        return;

        bool LayerHasApparel(ApparelLayerDef layerDef)
        {
            var selectedLayers = SelectedLayers;
            SelectedLayers = [layerDef];
            ListingApparelToShow();
            SelectedLayers = selectedLayers;
            return apparelListToShow.Count != 0;
        }
    }

    private void DoSelectedEntryList(Rect outerRect)
    {
        var headerRect = new Rect(outerRect.x, outerRect.y, outerRect.width, Text.LineHeight);
        Widgets.DrawBoxSolidWithOutline(headerRect, new Color(0.18f, 0.18f, 0.2f), new Color(0.36f, 0.36f, 0.4f));
        Widgets.Label(new Rect(headerRect.x + 3f, headerRect.y, headerRect.width, headerRect.height), "TransmogWardrobe.Selected".Translate());
        outerRect.yMin += Text.LineHeight + 1f;

        if (transmog.Count == 0)
        {
            Widgets.Label(new Rect(outerRect.x, outerRect.y + 4f, outerRect.width, Text.LineHeight * 4f), "TransmogWardrobe.NothingSelected".Translate());
            return;
        }

        var itemRect = outerRect;
        itemRect.xMax -= GenUI.ScrollBarWidth;
        var viewRect = itemRect;
        viewRect.height = selectedEntryListToShow.Sum(group => group.Value.Count == 0 ? 0 : group.Value.Count + 1) * SelectedRowHeight;

        var anyMouseOvered = false;
        var curY = itemRect.y;
        Widgets.BeginScrollView(outerRect, ref listScrollPosition, viewRect);
        foreach (var (layer, entries) in selectedEntryListToShow)
        {
            if (entries.Count == 0) continue;

            var groupRect = new Rect(itemRect.x, curY, itemRect.width, SelectedRowHeight);
            Widgets.DrawTitleBG(groupRect);
            Widgets.Label(new Rect(groupRect.x + SelectedRowHeight, groupRect.y, groupRect.width - SelectedRowHeight, groupRect.height), layer.label);
            Widgets.DrawLineHorizontal(groupRect.x, groupRect.y, groupRect.width);
            curY += SelectedRowHeight;

            foreach (var entry in entries)
            {
                var rowRect = new Rect(itemRect.x, curY, itemRect.width, SelectedRowHeight);
                var iconRect = new Rect(rowRect.x + 2f, rowRect.y + 2f, SelectedRowHeight - 4f, SelectedRowHeight - 4f);
                var editRect = new Rect(rowRect.xMax - SelectedRowHeight + 2f, rowRect.y + 2f, SelectedRowHeight - 4f, SelectedRowHeight - 4f);
                var hasConflict = HasConflict(entry);
                var textRect = new Rect(iconRect.xMax + 4f, rowRect.y,
                    editRect.xMin - iconRect.xMax - 8f - (hasConflict ? ConflictLabelWidth : 0f), rowRect.height);

                // 悬停一条时，和它撞层的其它条目标成红色
                if (mouseOveredEntry is not null && mouseOveredEntry != entry && Conflicts(transmog.DefOf(entry), transmog.DefOf(mouseOveredEntry)))
                    Widgets.DrawRectFast(rowRect, new Color(0.5f, 0f, 0f, 0.15f));

                if (Mouse.IsOver(rowRect))
                {
                    anyMouseOvered = true;
                    mouseOveredEntry = entry;
                    Widgets.DrawRectFast(rowRect, new Color(0.7f, 0.7f, 1f, 0.2f));
                    if (Widgets.ButtonInvisible(editRect))
                    {
                        RunSafely(() => transmog.OpenEditor(entry));
                    }
                    else if (!Mouse.IsOver(editRect) && Event.current is { type: EventType.mouseDown, button: 0 })
                    {
                        Event.current.Use();
                        RunSafely(() => transmog.Remove(entry));
                        RequestListRefresh();
                    }
                }

                var apparel = transmog.ApparelOf(entry);
                if (apparel is not null) Widgets.ThingIcon(iconRect, apparel);
                Widgets.Label(textRect, (transmog.DefOf(entry)?.LabelCap ?? "").Truncate(textRect.width));
                TooltipHandler.TipRegion(textRect, "TransmogWardrobe.Remove".Translate());
                TooltipHandler.TipRegion(editRect, "TransmogWardrobe.Edit".Translate());
                Widgets.DrawTextureFitted(editRect, PaintTex, 1f);
                if (hasConflict)
                {
                    GUI.color = new Color(1f, 0.5f, 0.5f);
                    Widgets.Label(new Rect(editRect.xMin - ConflictLabelWidth, rowRect.y, ConflictLabelWidth - 4f, rowRect.height), "TransmogWardrobe.Conflict".Translate());
                    GUI.color = Color.white;
                }

                curY += SelectedRowHeight;
            }
        }

        Widgets.EndScrollView();
        if (!anyMouseOvered) mouseOveredEntry = null;
    }

    private void DoOutfitPreview(Rect rect)
    {
        rect = rect.ContractedBy(10f);
        var originalRenderTree = pawn.Drawer.renderer.renderTree;
        try
        {
            // 预览走独立的渲染树，不动殖民者本体的渲染缓存；服装列表由渲染补丁换成 preApparelsApparel
            pawn.Drawer.renderer.renderTree = selPawnRenderTree;
            inDialogPortraitRequest = true;
            GUI.DrawTexture(rect, PortraitsCache.Get(pawn, rect.size, pawnPreviewRot, new Vector3(0f, 0f, 0.32f), 1f, true, true, true,
                preApparelsApparel.Count != 0));
        }
        finally
        {
            inDialogPortraitRequest = false;
            pawn.Drawer.renderer.renderTree = originalRenderTree;
        }

        var leftRect = new Rect(rect.x, rect.y + 17.5f + rect.height / 2f - 12f, 20f, 20f);
        Widgets.DrawTextureFitted(leftRect, TexUI.ArrowTexLeft, 0.75f);
        if (Widgets.ButtonInvisible(leftRect)) pawnPreviewRot.Rotate(RotationDirection.Clockwise);

        var rightRect = new Rect(rect.xMax - 20f, leftRect.y, 20f, 20f);
        Widgets.DrawTextureFitted(rightRect, TexUI.ArrowTexRight, 0.75f);
        if (Widgets.ButtonInvisible(rightRect)) pawnPreviewRot.Rotate(RotationDirection.Counterclockwise);
    }

    private void DoBodyDiagram(Rect rect)
    {
        string tip = "TransmogWardrobe.Tip.BodyPartClick".Translate();
        TooltipHandler.TipRegion(rect, tip + "\n" + "TransmogWardrobe.Tip.BodyPartRightClick".Translate());
        Widgets.BeginGroup(rect);
        DoPawnBodySeparatedByParts(rect.AtZero());
        Widgets.EndGroup();
    }

    private void DoPawnBodySeparatedByParts(Rect rect)
    {
        var mousePosition = Event.current.mousePosition;
        var isInAnyPolygon = false;
        foreach (var (id, (_, groups)) in existParts)
        {
            var polygons = buttonColliders[id];
            var pos = new Vector2(polygons.Min(p => p.Min(v => v.x)), polygons.Min(p => p.Min(v => v.y)));
            var size = new Vector2(polygons.Max(p => p.Max(v => v.x)), polygons.Max(p => p.Max(v => v.y))) - pos;

            if (Mouse.IsOver(rect) && polygons.Any(p => PolygonCollider.IsInPolygon(p, mousePosition)))
            {
                isInAnyPolygon = true;
                highlightedGroups = groups;
                if (Event.current is { type: EventType.mouseUp, button: 0 })
                {
                    SelectedBodypartGroups = SelectedBodypartGroups is not null && groups.SequenceEqual(SelectedBodypartGroups) ? null : groups;
                    layerListingRequest = true;
                }
                else if (Event.current is { type: EventType.mouseUp, button: 1 })
                {
                    Event.current.Use();
                    OpenBodyPartMenu(groups);
                }
            }

            var partHasSelGroups = SelectedBodypartGroups?.All(groups.Contains) ?? false;
            var partHasHlGroups = highlightedGroups?.All(groups.Contains) ?? false;
            var partHasHlApGroups = mouseOvered is not null && mouseOvered.apparel.bodyPartGroups.Intersect(groups).Any();

            // 这个部位能穿的服装所在的层数，以及其中已被幻化覆盖的层数，决定填充的深浅
            var allLayersCount = SelectedLayers.Count(layer => allApparels
                .Where(a => a.apparel.layers.Contains(layer))
                .Any(a => groups.Any(g => a.apparel.bodyPartGroups.Contains(g))));
            var wearLayersCount = SelectedLayers.Count(layer => selectedDefs
                .Where(a => allApparels.Contains(a) && a.apparel.layers.Contains(layer))
                .Any(a => groups.Any(g => a.apparel.bodyPartGroups.Contains(g))));
            var alpha = new Color(1f, 1f, 1f, allLayersCount != 0 ? wearLayersCount / (float)allLayersCount : 0f);
            var tint = (partHasSelGroups ? new Color(0.5f, 0.75f, 1f, 1f) : Color.white)
                       * (partHasHlGroups ? Color.white : new Color(0.7f, 0.7f, 0.7f, 1f))
                       + (partHasHlApGroups ? new Color(0.3f, 0.3f, 0.15f, 0.1f) : Color.clear);

            if (unfilledParts.TryGetValue((DrawGender, id), out var unfilled) && unfilled is not null) DrawPart(pos, size, unfilled, tint);
            if (alpha.a > 0f && filledParts.TryGetValue((DrawGender, id), out var filled) && filled is not null) DrawPart(pos, size, filled, tint * alpha);
        }

        if (isInAnyPolygon) return;

        highlightedGroups = null;
        // 点在线稿的空白处取消部位筛选
        var figureWidth = svgViewBox.width * rect.height / svgViewBox.height;
        var figureRect = new Rect((rect.width - figureWidth) / 2f, rect.y, figureWidth, rect.height);
        if (SelectedBodypartGroups is not null && Mouse.IsOver(figureRect) && Event.current is { type: EventType.mouseUp, button: 0 })
        {
            SelectedBodypartGroups = null;
            layerListingRequest = true;
        }
    }

    private static void DrawPart(Vector2 pos, Vector2 size, Texture texture, Color color)
    {
        var previousColor = GUI.color;
        GUI.color = color;
        Widgets.DrawTextureFitted(new Rect(pos, size), texture, 1f);
        GUI.color = previousColor;
    }

    // 右键身体部位：直接为这个部位挑外观。仓库里有的排前面，和已选服装撞层的排后面
    private void OpenBodyPartMenu(List<BodyPartGroupDef> groups)
    {
        string selectedSuffix = "TransmogWardrobe.MenuSelected".Translate();
        string conflictSuffix = "TransmogWardrobe.Conflict".Translate();
        var options = allApparels
            .Where(a => a.apparel.bodyPartGroups.Any(groups.Contains))
            .OrderBy(a => IsInStorage(a) ? 0 : 1)
            .ThenBy(a => ConflictsWithSelection(a) ? 1 : 0)
            .ThenBy(a => a.label, StringComparer.OrdinalIgnoreCase)
            .Select(a =>
            {
                var label = a.LabelCap;
                if (apparelCounts.TryGetValue(a, out var count) && count > 0) label += $" ({count})";
                if (transmog.Contains(a)) label += $" ({selectedSuffix})";
                else if (ConflictsWithSelection(a)) label += $" ({conflictSuffix})";
                return new FloatMenuOption(label, () => SelectApparel(a));
            })
            .ToList();
        if (options.Count == 0) options.Add(new FloatMenuOption("TransmogWardrobe.NoApparels".Translate(), null));

        Find.WindowStack.Add(new FloatMenu(options));
    }

    private static bool InfoCardButtonWorker(Rect rect)
    {
        MouseoverSounds.DoRegion(rect);
        TooltipHandler.TipRegionByKey(rect, "DefInfoTip");
        var result = Widgets.ButtonImage(rect, TexButton.Info, GUI.color);
        UIHighlighter.HighlightOpportunity(rect, "InfoCard");
        return result;
    }
}
