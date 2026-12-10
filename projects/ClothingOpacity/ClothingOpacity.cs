using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Parts;
using UnityEngine;
using UnityEngine.Rendering;
using WfSystem.ResourceManagement;
#if KCES2
using CRCEdit;
using KCES2;
using MaidEdit;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#endif

namespace MODDEV.ClothingOpacity
{
#if KCES2
    [BepInPlugin(PluginId, PluginName, "0.9.10")]
    [BepInProcess("CR EditSystem.exe")]
#else
    [BepInPlugin(PluginId, PluginName, "0.9.10")]
    [BepInProcess("CRC 3D 3.exe")]
#endif
    public sealed class ClothingOpacity : BaseUnityPlugin
    {
        private const string PluginId = "moddev.clothingopacity";
        private const string PluginName = "MODDEV Clothing Opacity";
        private const string SaveTag = PluginId + ".percent";
        private const string BaseColor = "_BaseColor";
        private const string GameColor = "_Color";
        private const string SourceBlend = "_SrcBlend";
        private const string DestinationBlend = "_DstBlend";
        private const string DepthWrite = "_ZWrite";
        private const string Premultiply = "_ALPHAPREMULTIPLY_ON";
        private const string DefaultOutfits = "crc2_dress173_wear_i_.menu:0;crc2_dress155_wear_i_.menu:0";
        private const string LayeredMenu = "crc2_dress155_wear_i_.menu";
        private const int SheerMaterial = 1;
        private static readonly MPN[] SwimwearCategories = { MPN.mizugi, MPN.mizugi_top, MPN.mizugi_buttom };
        private static readonly MPN[] SwimwearBottomCategories = { MPN.mizugi, MPN.mizugi_buttom };
        private static readonly MPN[] CoveringCategories = { MPN.wear, MPN.skirt, MPN.onepiece };
        private static readonly int[] UnderwearSlots = { (int)TBody.SlotID.bra, (int)TBody.SlotID.panz, (int)TBody.SlotID.slip };
        private static readonly MPN[] UnderwearCategories = { MPN.bra, MPN.panz, MPN.slip };
        private static readonly Dictionary<MPN, TBody.SlotID> Slots = new Dictionary<MPN, TBody.SlotID>
        {
            [MPN.wear] = TBody.SlotID.wear,
            [MPN.skirt] = TBody.SlotID.skirt,
            [MPN.onepiece] = TBody.SlotID.onepiece,
            [MPN.jacket] = TBody.SlotID.jacket,
            [MPN.vest] = TBody.SlotID.vest,
            [MPN.shirt] = TBody.SlotID.shirt,
            [MPN.mizugi] = TBody.SlotID.mizugi,
            [MPN.mizugi_top] = TBody.SlotID.mizugi_top,
            [MPN.mizugi_buttom] = TBody.SlotID.mizugi_buttom,
            [MPN.bra] = TBody.SlotID.bra,
            [MPN.panz] = TBody.SlotID.panz,
            [MPN.slip] = TBody.SlotID.slip,
            [MPN.stkg] = TBody.SlotID.stkg,
            [MPN.shoes] = TBody.SlotID.shoes,
            [MPN.headset] = TBody.SlotID.headset,
            [MPN.glove] = TBody.SlotID.glove,
            [MPN.accha] = TBody.SlotID.accKubi,
            [MPN.acckubiwa] = TBody.SlotID.accKubiwa,
            [MPN.accanl] = TBody.SlotID.accAnl,
            [MPN.accxxx] = TBody.SlotID.accXXX,
            [MPN.acchat] = TBody.SlotID.accHat,
            [MPN.accshippo] = TBody.SlotID.accShippo
        };

        private static ClothingOpacity plugin;
        private readonly ConditionalWeakTable<Maid, Dictionary<MPN, OutfitState>> states =
            new ConditionalWeakTable<Maid, Dictionary<MPN, OutfitState>>();
        private readonly HashSet<MPN> registeredCategories = new HashSet<MPN>();
        private readonly Dictionary<ulong, Outfit> outfits = new Dictionary<ulong, Outfit>();
        private readonly Dictionary<ulong, string> diagnosticModels = new Dictionary<ulong, string>();
        private readonly ConditionalWeakTable<TBody, ColorRevision> colorRevisions = new ConditionalWeakTable<TBody, ColorRevision>();
        private readonly ConditionalWeakTable<Maid, Dictionary<MPN, ulong>> presetSwimwear =
            new ConditionalWeakTable<Maid, Dictionary<MPN, ulong>>();
        private readonly ConditionalWeakTable<TBody, ClothingMasks> clothingMasks =
            new ConditionalWeakTable<TBody, ClothingMasks>();
        private readonly ConditionalWeakTable<TMorphSkin, RegionMeshVisibility> hiddenMeshes =
            new ConditionalWeakTable<TMorphSkin, RegionMeshVisibility>();
        private static readonly FieldInfo NativeMeshField =
            typeof(TMorphSkin).GetField("m_mesh", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo NativeRendererField =
            typeof(TMorphSkin).GetField("smr_src", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly ConditionalWeakTable<Maid, GarmentLayerOrder> garmentLayerOrders =
            new ConditionalWeakTable<Maid, GarmentLayerOrder>();
        private readonly ConditionalWeakTable<SkinMaskMgr, Dictionary<uint, SkinMaskSource>> skinMaskSources =
            new ConditionalWeakTable<SkinMaskMgr, Dictionary<uint, SkinMaskSource>>();
        [ThreadStatic] private static SkinMaskSource executingMenu;

        private ConfigEntry<string> sourceMenu;
        private ConfigEntry<string> fabricMaterials;
        private ConfigEntry<string> additionalOutfits;
        private ConfigEntry<bool> listCandidates;
        private bool catalogChecked;
#if KCES2
        private ConfigEntry<KeyCode> toggleKey;
        private bool panelRequested = true;
        private SceneKCES2EditManager editor;
        private GameObject panel;
        private RectTransform background;
        private OpacityRow fabricRow;
        private OpacityRow sheerRow;
        private OpacityRow[] regionRows;
        private Button regionPager;
        private Text regionPageLabel;
        private int regionPage;
        private Outfit displayedOutfit;
        private const int RegionsPerPage = 4;
        private Button outfitSelector;
        private Text outfitLabel;
        private Outfit selectedOutfit;
        private KCES2SubCategoryController currentCategory;
        private ASubCategoryItemComponent lastSelectedList;
        private readonly List<MPN> activeCategories = new List<MPN>();
        private readonly List<Outfit> equippedOutfits = new List<Outfit>();
#endif

        private void Awake()
        {
            sourceMenu = Config.Bind("Outfit", "SourceMenu", "", "Catalog .menu name. Use the same name in both games.");
            fabricMaterials = Config.Bind("Outfit", "FabricMaterials", "", "Comma-separated material indices verified on this outfit.");
            additionalOutfits = Config.Bind("Outfits", "Additional", DefaultOutfits,
                "Semicolon-separated menu:material indices entries, for example outfit.menu:0,1;other.menu:0.");
            listCandidates = Config.Bind("Research", "LogCandidates", false, "Log wear menus with at least two distinct part-color tags.");
#if KCES2
            toggleKey = Config.Bind("Controls", "ToggleKey", KeyCode.F7, "Key to show or hide the clothing opacity panel. None disables the shortcut.");
#endif
            plugin = this;

            var harmony = new Harmony(PluginId);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PartsMenuManager), nameof(PartsMenuManager.GetMenu),
                new[] { typeof(string) }), prefix: Hook(nameof(EnsureRegistration)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PartsMenuManager), nameof(PartsMenuManager.GetMenu),
                new[] { typeof(ulong) }), prefix: Hook(nameof(EnsureRegistration)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Maid), "Update"), prefix: Hook(nameof(RestoreGarmentLayers)),
                postfix: Hook(nameof(UpdateMaid)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(TBody), "LateUpdate"), postfix: Hook(nameof(RenderBody)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Maid), "OnDestroy"), prefix: Hook(nameof(ReleaseMaid)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(TBody), nameof(TBody.UpdateInfinityColorAndAlphaMaskTrans)),
                postfix: Hook(nameof(MarkColorUpdate)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(Maid), nameof(Maid.ApplyPreset),
#if KCES2
                new[] { typeof(IMaidPresetCore), typeof(MaidPreset.ApplyTargetType), typeof(bool) }),
#else
                new[] { typeof(IMaidPresetCore), typeof(MaidPreset.ApplyTargetType), typeof(bool), typeof(string) }),
#endif
                prefix: Hook(nameof(TrackPresetSwimwear)), finalizer: Hook(nameof(CompletePresetCall)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PartsMenuManager), "SetProp"),
                prefix: Hook(nameof(KeepPresetSwimwear)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(TBody), nameof(TBody.FixSlotVisibleMask)),
                prefix: Hook(nameof(PrepareVisibilityMasks)), finalizer: Hook(nameof(RestoreVisibilityMasks)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PartsMenuManager), nameof(PartsMenuManager.Exec),
                new[] { typeof(Menu), typeof(Maid), typeof(bool), typeof(PropBase), typeof(MPN), typeof(Menu.DEFINE) }),
                prefix: Hook(nameof(BeginMenu)), finalizer: Hook(nameof(EndMenu)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(SkinMaskMgr), nameof(SkinMaskMgr.AddSkinMask)),
                prefix: Hook(nameof(CheckSkinMaskRegistration)), postfix: Hook(nameof(RecordSkinMaskSource)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(SkinMaskMgr), nameof(SkinMaskMgr.RemoveSkinMask)),
                postfix: Hook(nameof(ForgetSkinMaskSource)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(SkinMaskMgr), nameof(SkinMaskMgr.RemoveSkinMaskAll)),
                postfix: Hook(nameof(ForgetAllSkinMaskSources)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(SkinMaskMgr), nameof(SkinMaskMgr.FixSkinMask)),
                prefix: Hook(nameof(PrepareSkinMasks)), finalizer: Hook(nameof(RestoreSkinMasks)));
            foreach (string method in new[] { nameof(TMorphSkin.FixTriMask), nameof(TMorphSkin.VisibleVtxByPlane),
                nameof(TMorphSkin.VisibleVtxByBonwWeight) })
                harmony.Patch(AccessTools.DeclaredMethod(typeof(TMorphSkin), method),
                    prefix: Hook(nameof(PrepareNativeTriangles)), finalizer: Hook(nameof(FinishNativeTriangles)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(TMorphSkin), nameof(TMorphSkin.DeleteObj)),
                prefix: Hook(nameof(ReleaseHiddenMesh)));
#if KCES2
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MaidEditManager), nameof(MaidEditManager.Initialize)),
                prefix: Hook(nameof(EnsureRegistration)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PartEditManager), nameof(PartEditManager.OnCheckMenu)),
                prefix: Hook(nameof(CheckSourceVisibility)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(SceneKCES2EditManager), "Update"),
                postfix: Hook(nameof(ObserveEditor)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(KCES2EditItemListController), "OnSelectItem",
                new[] { typeof(IEditMenu) }), postfix: Hook(nameof(ObserveItemSelection)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AKCES2EditSlotItemListControllerBase), "OnSelectItem",
                new[] { typeof(IEditSlotMenu) }), postfix: Hook(nameof(ObserveItemSelection)));
#else
            GameMain.SetupCompletedEvent += EnsureRegistration;
#endif
        }

        private static HarmonyMethod Hook(string name) =>
            new HarmonyMethod(AccessTools.DeclaredMethod(typeof(ClothingOpacity), name));

        private void Update() => EnsureRegistration();

        private static void EnsureRegistration()
        {
            if (plugin.catalogChecked || !BasePartsManager<PartsMenuManager, Menu, MenuAssets>.isSetupCompleted)
                return;

            // Catalog lookups below can also pass through this hook.
            plugin.catalogChecked = true;
            plugin.RegisterOutfits();
        }

        private void RegisterOutfits()
        {
            var catalog = BasePartsManager<PartsMenuManager, Menu, MenuAssets>.assetList;
            if (listCandidates.Value)
            {
                foreach (var menu in catalog.Values.Where(menu => menu != null)
                    .OrderBy(menu => menu.fileName, StringComparer.Ordinal))
                {
                    if (TryGetCandidate(menu, out string model, out string[] colors))
                        Logger.LogInfo($"Opacity candidate: {menu.fileName} | {model} | {string.Join(", ", colors)}");
                }
            }

            var entries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string legacy = sourceMenu.Value.Trim();
            if (legacy.Length != 0)
                entries[legacy] = fabricMaterials.Value;
            foreach (string entry in additionalOutfits.Value.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var fields = entry.Split(new[] { ':' }, 2);
                if (fields.Length != 2 || fields[0].Trim().Length == 0)
                {
                    Logger.LogWarning($"Invalid opacity outfit entry: {entry}");
                    continue;
                }
                entries[fields[0].Trim()] = fields[1];
            }

            foreach (var entry in entries)
                RegisterOutfit(entry.Key, entry.Value);

            // RegisterRuntimeAsset mutates the same catalog. Snapshot the source menus first.
            var clothing = catalog.Values.Where(IsClothingMenu).ToArray();
            foreach (var menu in clothing)
                if (!outfits.ContainsKey(menu.id))
                    AddOutfit(menu, menu, null, null);

            // Old presets still refer to these menu IDs. Keep them resolvable without listing duplicate garments.
            var swimwearAndUnderwear = clothing.Where(menu => IsSwimwear(menu.category) ||
                UnderwearSlots.Contains((int)Slots[menu.category])).ToArray();
            var registered = new Dictionary<ulong, ulong>();
            foreach (var menu in swimwearAndUnderwear.Where(menu => menu.parentId == 0))
                RegisterLegacyVariant(menu, 0, registered);
            foreach (var menu in swimwearAndUnderwear.Where(menu => menu.parentId != 0))
            {
                registered.TryGetValue(menu.parentId, out ulong parent);
                RegisterLegacyVariant(menu, parent, registered);
            }
            Logger.LogInfo($"Opacity clothing: {clothing.Length} original menus, {registered.Count} legacy swimwear and underwear menus.");
        }

        private static bool IsClothingMenu(Menu menu) => menu != null &&
            Slots.ContainsKey(menu.category) && !menu.isDelete && !menu.isDiff && !menu.hideInEdit &&
            !string.IsNullOrEmpty(menu.fileName) && menu.commandList?.Length > 0;

        private void RegisterLegacyVariant(Menu menu, ulong parent, Dictionary<ulong, ulong> registered)
        {
            if (RegisterVariant(menu, null, null, parent, out ulong id, hideInEdit: true))
                registered.Add(menu.id, id);
        }

        private void RegisterOutfit(string name, string materialIndices)
        {
            var original = PartsMenuManager.GetMenu(name);
            if (!TryGetCandidate(original, out string modelName, out _))
            {
                Logger.LogWarning($"Opacity outfit skipped: no matching multicolor wear menu ({name}).");
                return;
            }
            if (listCandidates.Value)
                diagnosticModels[original.id] = modelName;
            if (!TryReadIndices(materialIndices, out int[] fabricIndices))
            {
                Logger.LogWarning($"No valid fabric material indices for {name}. Enable LogCandidates and equip the original to inspect them.");
                return;
            }

            AddOutfit(original, original, modelName, fabricIndices);
            RegisterVariant(original, modelName, fabricIndices, 0, out _, hideInEdit: true);
        }

        private bool RegisterVariant(Menu original, string modelName, int[] fabricIndices, ulong parent, out ulong id,
            bool hideInEdit = false)
        {
            // The native command and color definitions are read-only here and can be shared.
            var clone = (Menu)AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(original, null);
            clone.fileName = "moddev_opacity_" + original.fileName.ToLowerInvariant();
            id = clone.id = AssetManager.GetHashIgnoreCase(clone.fileName);
            clone.guid = clone.id;
            clone.parentId = parent;
            clone.hideInEdit = hideInEdit;
            // KCES2 uses the portion before the first space as the searchable name.
            clone.itemName = "[透過]" + original.GetItemNameTranslation("ja", false);
            clone.itemNameTermData = null;
#if KCES2
            clone.itemNameTerm = null;
            clone.infoTextTerm = null;
#endif
            if (!PartsMenuManager.RegisterMenu(clone))
                return false;

            AddOutfit(original, clone, modelName, fabricIndices);
            if (fabricIndices != null || listCandidates.Value)
                Logger.LogInfo($"Opacity outfit registered: {clone.fileName} ({id}).");
            return true;
        }

        private void AddOutfit(Menu original, Menu equippedMenu, string modelName, int[] fabricIndices)
        {
            bool firstMaterialOnly = fabricIndices?.Length == 1 && fabricIndices[0] == 0;
            bool separateSheer = firstMaterialOnly && string.Equals(original.fileName, LayeredMenu, StringComparison.OrdinalIgnoreCase);
            string regionModel = null;
            var regions = OpacityRegionProfiles.Match(original, true, out regionModel);
            outfits.Add(equippedMenu.id, new Outfit(original.id, equippedMenu.category,
                EnglishOutfitName(original), modelName, SaveTag + "." + equippedMenu.fileName.ToLowerInvariant(),
                fabricIndices, separateSheer, regionModel, regions));
            registeredCategories.Add(equippedMenu.category);
        }

        private static string EnglishOutfitName(Menu menu)
        {
            var translated = menu.GetItemNameTranslation("en", false);
            if (!string.IsNullOrWhiteSpace(translated) && translated.All(c => c >= ' ' && c <= '~'))
                return translated;
            if (string.Equals(menu.fileName, OpacityRegionProfiles.TrainingMenu, StringComparison.OrdinalIgnoreCase))
                return "Women's Training Wear Top";
            if (string.Equals(menu.fileName, LayeredMenu, StringComparison.OrdinalIgnoreCase))
                return "Asymmetric Sheer Layered Top";
            return !string.IsNullOrEmpty(menu.fileName) && menu.fileName.All(c => c >= ' ' && c <= '~')
                ? System.IO.Path.GetFileNameWithoutExtension(menu.fileName) : "Outfit";
        }

        private static bool TryGetCandidate(Menu menu, out string model, out string[] colors)
        {
            model = null;
            colors = Array.Empty<string>();
            if (menu == null || menu.category != MPN.wear || !menu.isGroupLeader || menu.isDiff ||
                menu.hideInEdit || menu.commandList == null)
                return false;

            var commands = menu.commandList.TakeWhile(command => command.type != Menu.Command.Type.endcommand).ToArray();
            var models = commands.Where(command => command.type == Menu.Command.Type.additem).ToArray();
            if (models.Length != 1 || models[0].args.Length < 1 || models[0].args.Length > 2 ||
                (models[0].args.Length == 2 && models[0].args[1] != "wear"))
                return false;

            colors = commands
                .Where(command => (command.type == Menu.Command.Type.partcolor ||
                    command.type == Menu.Command.Type.partcolorrgb) && command.args.Length >= 6 &&
                    command.args[0] == "wear")
                .SelectMany(command => command.args.Skip(5))
                .Select(tag => tag.Split(':')[0])
                .Where(tag => !string.IsNullOrWhiteSpace(tag))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            model = models[0].args[0];
            return colors.Length >= 2;
        }

        private static bool TryReadIndices(string value, out int[] indices)
        {
            indices = null;
            var parsed = new SortedSet<int>();
            foreach (string text in value.Split(','))
            {
                if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                    return false;
                parsed.Add(index);
            }

            indices = parsed.ToArray();
            return true;
        }

        private static void UpdateMaid(Maid __instance)
        {
            EnsureRegistration();
            if (__instance.IsAllProcPropBusy)
                return;
            plugin.presetSwimwear.Remove(__instance);
            if (__instance.body0 == null)
                return;

            if (plugin.diagnosticModels.Count > 0)
                plugin.ReportMaterials(__instance);
        }

        private static void RenderBody(TBody __instance)
        {
            var maid = __instance.maid;
            if (maid != null && ReferenceEquals(maid.body0, __instance) &&
                !maid.IsAllProcPropBusy && plugin.outfits.Count > 0)
            {
                RestoreGarmentLayers(maid);
                plugin.Render(maid);
            }
        }

        private static void TrackPresetSwimwear(Maid __instance, IMaidPresetCore __0, MaidPreset.ApplyTargetType __1)
        {
            plugin.presetSwimwear.Remove(__instance);
            if (__1 == MaidPreset.ApplyTargetType.Body || __0?.propData == null)
                return;

            EnsureRegistration();
            using (var reader = new System.IO.BinaryReader(new System.IO.MemoryStream(__0.propData)))
            {
                foreach (var prop in Maid.DeserializePropPre(reader, out _))
                {
                    if (IsSwimwear((MPN)prop.idx) && plugin.outfits.TryGetValue(prop.nFileNameRID, out var outfit) &&
                        outfit.Category == (MPN)prop.idx && HasSwimwearOpacity(prop, outfit))
                        plugin.presetSwimwear.GetOrCreateValue(__instance)[outfit.Category] = prop.nFileNameRID;
                }
            }
        }

        private static void CompletePresetCall(Maid __instance, Exception __exception)
        {
            if (__exception != null || !__instance.IsAllProcPropBusy)
                plugin.presetSwimwear.Remove(__instance);
        }

        private static bool IsSwimwear(MPN category) =>
            category == MPN.mizugi || category == MPN.mizugi_top || category == MPN.mizugi_buttom;

        private static bool HasSwimwearOpacity(MaidProp prop, Outfit outfit)
        {
            if (prop.nFileNameRID != outfit.SourceId)
                return true;

            var key = new SlotPair<int>(Slots[outfit.Category], 0);
            if (!prop.m_dicMaterialProp.TryGetValue(key, out var saved))
                return false;

            return IsAdjusted(outfit.Tag) || outfit.RegionTags?.Any(tag => tag != null && IsAdjusted(tag)) == true ||
                outfit.HiddenRegionTags?.Any(tag => tag != null && Read(tag) == "1") == true;

            bool IsAdjusted(string tag) => ParseOpacity(Read(tag)) < 100;
            string Read(string tag) => saved.TryGetValue(tag, out var property) &&
                (property.Key == 0 || property.Key == prop.nFileNameRID) ? property.Value?.strValue : null;
        }

        private static bool KeepPresetSwimwear(Maid __0, Menu __1, bool __2, string __3)
        {
            // Other equipped items can request a native swimwear removal menu as they reload.
            if (__2 || !__1.isDelete || !plugin.presetSwimwear.TryGetValue(__0, out var restored))
                return true;

            MPN category = __1.category;
            if (__3 != null && !Enum.TryParse(__3, out category))
                return true;
            // An equipped garment's explicit native exclusion takes precedence over preset recovery.
            if (ReferenceEquals(executingMenu.Body, __0.body0) && executingMenu.Prop != null &&
                executingMenu.Menu?.isDelete == false && Slots.ContainsKey((MPN)executingMenu.Prop.idx) &&
                !IsSwimwear((MPN)executingMenu.Prop.idx))
                return true;
            return !restored.TryGetValue(category, out ulong id) || __0.GetProp(category)?.nFileNameRID != id;
        }

        private static void PrepareVisibilityMasks(TBody __instance, out VisibilityChanges __state)
        {
            __state = null;
            if (plugin.clothingMasks.TryGetValue(__instance, out var masks))
            {
                foreach (var entry in masks.Active)
                {
                    var slot = entry.Key;
                    if (slot.obj == null || !ReferenceEquals(slot.listMaskSlot, entry.Value) ||
                        !entry.Value.Any(index => IsUnderlyingUnderwear(slot, index)))
                        continue;

                    // The original per-slot list is restored after the native visibility pass.
                    __state = __state ?? new VisibilityChanges();
                    __state.Underwear.Add((slot, entry.Value));
                    slot.listMaskSlot = entry.Value.Where(index => !IsUnderlyingUnderwear(slot, index)).ToList();
                }
            }
            AddSwimwearCoverMasks(__instance, ref __state);
        }

        private static bool IsUnderlyingUnderwear(TBodySkin slot, int index) =>
            index != (int)slot.SlotId && UnderwearSlots.Contains(index);

        private static Menu GetCurrentMenu(MaidProp prop)
        {
            ulong id = prop?.nTempFileNameRID ?? 0;
            if (id == 0)
                id = prop?.nFileNameRID ?? 0;
            return id == 0 ? null : PartsMenuManager.GetMenu(id);
        }

        private static IEnumerable<MPN> GetSwimwearRemovals(Menu menu)
        {
            if (menu?.commandList == null)
                yield break;

            foreach (var command in menu.commandList)
            {
                if (command.type == Menu.Command.Type.endcommand)
                    yield break;
                if (command.type != Menu.Command.Type.アイテム || command.args == null || command.args.Length == 0)
                    continue;

                var removal = PartsMenuManager.GetMenu(command.args[0]);
                if (removal?.isDelete != true)
                    continue;

                MPN category = removal.category;
                for (int index = 1; index < command.args.Length; index++)
                {
                    string argument = command.args[index];
                    if (argument?.StartsWith("mpn=", StringComparison.Ordinal) == true &&
                        Enum.TryParse(argument.Substring(4), out MPN overrideCategory))
                        category = overrideCategory;
                }
                if (IsSwimwear(category))
                    yield return category;
            }
        }

        private static void AddSwimwearCoverMasks(TBody body, ref VisibilityChanges changes)
        {
            var maid = body.maid;
            if (!SwimwearCategories.Any(IsAdjustedSwimwear))
                return;

            // Keep the saved garment equipped, but let the game's visibility pass hide it
            // whenever a visible outer garment explicitly requests its removal.
            foreach (MPN category in CoveringCategories)
            {
                foreach (MPN removal in GetSwimwearRemovals(GetCurrentMenu(maid.GetProp(category))))
                {
                    if (!IsAdjustedSwimwear(removal))
                        continue;

                    int hiddenSlot = (int)Slots[removal];
                    foreach (var cover in body.GetSlotListFromMPN(category))
                    {
                        if (cover.obj == null || (int)cover.SlotId >= hiddenSlot || cover.listMaskSlot.Contains(hiddenSlot))
                            continue;

                        changes = changes ?? new VisibilityChanges();
                        changes.Swimwear.Add((cover.listMaskSlot, hiddenSlot));
                        cover.listMaskSlot.Add(hiddenSlot);
                    }
                }
            }

            bool IsAdjustedSwimwear(MPN category)
            {
                var outfit = plugin.GetEquippedOutfit(maid, category);
                return outfit != null && HasSwimwearOpacity(maid.GetProp(category), outfit);
            }
        }

        private static void RestoreVisibilityMasks(VisibilityChanges __state)
        {
            if (__state == null)
                return;
            foreach (var entry in __state.Swimwear)
                entry.Masks.Remove(entry.Slot);
            foreach (var entry in __state.Underwear)
                entry.Slot.listMaskSlot = entry.Original;
        }

        private static uint SkinMaskKey(TBody.SlotID slot, int subNo) =>
            (uint)(((int)slot << 16) + subNo);

        private static void BeginMenu(Menu __0, Maid __1, PropBase __3, out SkinMaskSource __state)
        {
            __state = executingMenu;
            if (__1 != null)
                RestoreGarmentLayers(__1);
            executingMenu = new SkinMaskSource(__1?.body0, __3, __0);
        }

        private static void EndMenu(SkinMaskSource __state) => executingMenu = __state;

        private static void CheckSkinMaskRegistration(TBody.SlotID __0, int __1,
            Dictionary<uint, Texture2D> ___m_skinMaskTexs, out bool __state)
        {
            // The native method uses Dictionary.Add. A failed load leaves the previous entry intact.
            __state = ___m_skinMaskTexs != null && ___m_skinMaskTexs.ContainsKey(SkinMaskKey(__0, __1));
        }

        private static void RecordSkinMaskSource(SkinMaskMgr __instance, TBody.SlotID __0, int __1,
            TBody ___m_tbody, Dictionary<uint, Texture2D> ___m_skinMaskTexs, bool __state)
        {
            uint key = SkinMaskKey(__0, __1);
            if (!__state && ___m_skinMaskTexs != null && ___m_skinMaskTexs.ContainsKey(key) &&
                executingMenu.Prop != null && executingMenu.MenuId != 0 &&
                ReferenceEquals(executingMenu.Body, ___m_tbody))
                plugin.skinMaskSources.GetOrCreateValue(__instance)[key] = executingMenu;
        }

        private static void ForgetSkinMaskSource(SkinMaskMgr __instance, TBody.SlotID __0, int __1, bool __result)
        {
            if (__result && plugin.skinMaskSources.TryGetValue(__instance, out var sources))
                sources.Remove(SkinMaskKey(__0, __1));
        }

        private static void ForgetAllSkinMaskSources(SkinMaskMgr __instance) =>
            plugin.skinMaskSources.Remove(__instance);

        private static void PrepareSkinMasks(SkinMaskMgr __instance, TBody ___m_tbody,
            ref Dictionary<uint, Texture2D> ___m_skinMaskTexs, out Dictionary<uint, Texture2D> __state)
        {
            __state = null;
            if (___m_tbody == null || ___m_skinMaskTexs == null ||
                !plugin.skinMaskSources.TryGetValue(__instance, out var sources) ||
                !plugin.clothingMasks.TryGetValue(___m_tbody, out var masks) || masks.Active.Count == 0)
                return;

            Dictionary<uint, Texture2D> filtered = null;
            foreach (var entry in ___m_skinMaskTexs)
            {
                if (!sources.TryGetValue(entry.Key, out var source) || !masks.IsTransparent(source))
                    continue;

                // Both native managers compose from their registered textures without changing the registrations.
                filtered = filtered ?? new Dictionary<uint, Texture2D>(___m_skinMaskTexs);
                filtered.Remove(entry.Key);
            }

            if (filtered == null)
                return;
            __state = ___m_skinMaskTexs;
            ___m_skinMaskTexs = filtered;
        }

        private static void RestoreSkinMasks(ref Dictionary<uint, Texture2D> ___m_skinMaskTexs,
            Dictionary<uint, Texture2D> __state)
        {
            if (__state != null)
                ___m_skinMaskTexs = __state;
        }

        private static void PrepareNativeTriangles(TMorphSkin __instance, out RegionMeshVisibility __state)
        {
            if (!plugin.hiddenMeshes.TryGetValue(__instance, out __state))
                return;
            try
            {
                __state.BeginNativeUpdate();
            }
            catch (Exception error)
            {
                plugin.hiddenMeshes.Remove(__instance);
                __state = null;
                plugin.Logger.LogWarning($"Could not restore clothing triangles before a native update: {error.Message}");
            }
        }

        private static void FinishNativeTriangles(TMorphSkin __instance, RegionMeshVisibility __state)
        {
            if (__state == null || !plugin.hiddenMeshes.TryGetValue(__instance, out var current) || current != __state)
                return;
            try
            {
                __state.EndNativeUpdate();
            }
            catch (Exception error)
            {
                __state.Restore();
                plugin.Logger.LogWarning($"Could not reapply clothing mesh visibility: {error.Message}");
            }
        }

        private static void ReleaseHiddenMesh(TMorphSkin __instance)
        {
            if (!plugin.hiddenMeshes.TryGetValue(__instance, out var visibility))
                return;
            visibility.Restore();
            plugin.hiddenMeshes.Remove(__instance);
        }

        private void ApplyHiddenMesh(OutfitState active, TBodySkin slot, uint hidden)
        {
            if (hidden == 0 || slot?.morph == null)
                return;
            var morph = slot.morph;
            active.CurrentMeshes.Add(morph);
            var mesh = NativeMeshField?.GetValue(morph) as Mesh;
            if (mesh == null)
                return;
            if (hiddenMeshes.TryGetValue(morph, out var previous))
            {
                if (previous.Hidden == hidden && previous.Mesh == mesh)
                    return;
                ReleaseHiddenMesh(morph);
            }
            if (active.FailedMeshes.TryGetValue(morph, out uint failed) && failed == hidden)
                return;
            active.FailedMeshes.Remove(morph);

            RegionMeshVisibility visibility = null;
            try
            {
                var renderer = NativeRendererField?.GetValue(morph) as SkinnedMeshRenderer;
                if (renderer == null || renderer.sharedMesh != mesh)
                    throw new InvalidOperationException("The garment's active renderer does not use its native mesh.");
                visibility = new RegionMeshVisibility(mesh, morph.m_OriVert.nSubMeshOriTri, slot.MaterialMgr,
                    active.Outfit.GetRegionBinding, hidden);
                visibility.Apply();
                hiddenMeshes.Add(morph, visibility);
                active.Meshes.Add(morph);
            }
            catch (Exception error)
            {
                visibility?.Restore();
                active.FailedMeshes[morph] = hidden;
                Logger.LogWarning($"Clothing mesh visibility could not be applied for {active.Outfit.Name}: {error.Message}");
            }
        }

        private static void MarkColorUpdate(TBody __instance)
        {
            if (plugin.colorRevisions.TryGetValue(__instance, out var revision))
                revision.Value++;
        }

        private static void ReleaseMaid(Maid __instance) => plugin.ClearState(__instance);

        private static void RestoreGarmentLayers(Maid __instance)
        {
            if (plugin.garmentLayerOrders.TryGetValue(__instance, out var layers))
                layers.Restore();
        }

        private void ClearState(Maid maid)
        {
            RestoreGarmentLayers(maid);
            garmentLayerOrders.Remove(maid);
            if (!states.TryGetValue(maid, out var activeOutfits))
                return;
            foreach (var active in activeOutfits.Values)
                active.Restore();
            states.Remove(maid);
        }

        private void ReportMaterials(Maid maid)
        {
            ulong id = maid.GetProp(MPN.wear)?.nFileNameRID ?? 0;
            if (!diagnosticModels.TryGetValue(id, out string model))
                return;
            var materials = FindMaterials(maid, model);
            if (materials == null)
                return;

            diagnosticModels.Remove(id);
            for (int index = 0; index < materials.GetMaterialCount(); index++)
            {
                var material = materials.GetMaterial(index);
                if (material != null)
                    Logger.LogInfo($"Opacity material: {model} | {index} | {material.name} | {material.shader?.name} | supported={FabricState.Supports(material)}");
            }
        }

        private static MaterialMgr FindMaterials(Maid maid, string model)
        {
            var slot = maid.body0.GetSlot((int)TBody.SlotID.wear);
            return slot != null && slot.obj != null &&
                string.Equals(slot.m_strModelFileName, model, StringComparison.OrdinalIgnoreCase)
                ? slot.MaterialMgr : null;
        }

        private Outfit GetEquippedOutfit(Maid maid, MPN category)
        {
            if (maid == null || maid.body0 == null)
                return null;

            var prop = maid.GetProp(category);
            return prop != null && (prop.nTempFileNameRID == 0 || prop.nTempFileNameRID == prop.nFileNameRID) &&
                outfits.TryGetValue(prop.nFileNameRID, out var outfit) && outfit.Category == category ? outfit : null;
        }

        private Outfit GetRenderOutfit(Maid maid, MPN category)
        {
            var prop = maid.GetProp(category);
            if (prop == null || !outfits.TryGetValue(prop.nFileNameRID, out var outfit) || outfit.Category != category)
                return null;
            if (prop.nTempFileNameRID == 0 || prop.nTempFileNameRID == prop.nFileNameRID)
                return outfit;
            if (outfit.TemporaryOutfits.TryGetValue(prop.nTempFileNameRID, out var temporary))
                return temporary;

            if (!IsLinkedVariant(prop.nFileNameRID, outfit.SourceId, prop.strTempFileName))
                return null;
            var menu = PartsMenuManager.GetMenu(prop.nTempFileNameRID);
            if (menu == null || menu.isDelete)
                return null;

            var bindings = OpacityRegionProfiles.MatchForSlot(menu, Slots[category].ToString(), out string model);
            bool sameModel = outfit.Model != null && string.Equals(model, outfit.Model, StringComparison.OrdinalIgnoreCase);
            temporary = new Outfit(outfit.SourceId, category, outfit.Name, sameModel ? model : null, outfit.Tag,
                sameModel ? outfit.Indices : null, sameModel && outfit.SheerTag != null, model, bindings);
            outfit.TemporaryOutfits.Add(prop.nTempFileNameRID, temporary);
            return temporary;
        }

        private static bool IsLinkedVariant(ulong equipped, ulong source, string temporaryFile) =>
            HasReference(equipped, temporaryFile) || (source != equipped && HasReference(source, temporaryFile));

        private static bool MatchesReference(Dictionary<string, string> references, string filename) =>
            !string.IsNullOrEmpty(filename) && references.Values.Any(reference =>
                string.Equals(reference, filename, StringComparison.OrdinalIgnoreCase));

        private static bool HasReference(ulong id, string filename) =>
            PartsMenuManager.resourceReferenceList.TryGetValue(id, out var references) &&
            MatchesReference(references, filename);

        private static int ReadOpacity(Maid maid, Outfit outfit, string tag)
        {
            var saved = maid.LoadMaterialProperty(outfit.Category, Slots[outfit.Category], 0, tag);
            return ParseOpacity(saved?.strValue);
        }

        private static bool ReadHidden(Maid maid, Outfit outfit, int channel) =>
            maid.LoadMaterialProperty(outfit.Category, Slots[outfit.Category], 0, outfit.HiddenRegionTags[channel])
                ?.strValue == "1";

        private static int ParseOpacity(string value) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int opacity) ? Mathf.Clamp(opacity, 0, 100) : 100;

        private void Render(Maid maid)
        {
            var masks = clothingMasks.GetOrCreateValue(maid.body0);
            masks.Next.Clear();
            states.TryGetValue(maid, out var activeOutfits);
            foreach (MPN category in registeredCategories)
                RenderOutfit(maid, category, masks, ref activeOutfits);
            if (masks.ApplyChanges())
            {
                maid.body0.FixSlotVisibleMask();
                maid.body0.GetSlot((int)TBody.SlotID.body)?.morph?.FixTriMask();
            }
            ApplyUnderwearLayerOrder(maid, masks);
            ApplySwimwearLayerOrder(maid, masks);
        }

        private void ApplyUnderwearLayerOrder(Maid maid, ClothingMasks masks)
        {
            foreach (var entry in masks.Active)
            {
                var outer = entry.Key;
                if (UnderwearSlots.Contains((int)outer.SlotId) || !ReferenceEquals(outer.listMaskSlot, entry.Value))
                    continue;

                foreach (MPN category in UnderwearCategories)
                {
                    var inner = GetVisibleLayer(maid, category);
                    if (inner == null || (!entry.Value.Contains((int)inner.SlotId) &&
                        !CoversUnderwear(outer.m_ParentMPN, category)))
                        continue;

                    OrderGarmentPair(maid, inner, outer);
                }
            }
        }

        private static bool CoversUnderwear(MPN outer, MPN inner)
        {
            if (outer == MPN.onepiece)
                return true;
            if (outer == MPN.skirt)
                return inner == MPN.panz || inner == MPN.slip;
            return (outer == MPN.wear || outer == MPN.shirt || outer == MPN.vest || outer == MPN.jacket) &&
                (inner == MPN.bra || inner == MPN.slip);
        }

        private void ApplySwimwearLayerOrder(Maid maid, ClothingMasks masks)
        {
            if (masks.Active.Count == 0)
                return;

            var outer = GetVisibleLayer(maid, MPN.skirt);
            if (outer == null)
                return;

            var menu = GetCurrentMenu(maid.GetProp(MPN.skirt));
            if (menu == null || menu.isDelete)
                return;

            foreach (MPN category in SwimwearBottomCategories)
            {
                var inner = GetVisibleLayer(maid, category);
                if (inner == null || (!masks.Active.ContainsKey(outer) && !masks.Active.ContainsKey(inner)) ||
                    GetSwimwearRemovals(menu).Contains(category))
                    continue;

                if (OrderGarmentPair(maid, inner, outer))
                    return;
            }
        }

        private bool OrderGarmentPair(Maid maid, TBodySkin inner, TBodySkin outer)
        {
            var innerRenderer = GetVisibleRenderer(inner);
            var outerRenderer = GetVisibleRenderer(outer);
            if (innerRenderer == null || outerRenderer == null || innerRenderer == outerRenderer ||
                innerRenderer.sortingLayerID != outerRenderer.sortingLayerID ||
                innerRenderer.sortingOrder != outerRenderer.sortingOrder)
                return false;
            return garmentLayerOrders.GetOrCreateValue(maid).Apply(inner.MaterialMgr, outer.MaterialMgr);
        }

        private static SkinnedMeshRenderer GetVisibleRenderer(TBodySkin slot)
        {
            if (slot?.obj == null || !slot.boVisible || slot.morph == null || slot.MaterialMgr == null)
                return null;
            var renderer = NativeRendererField?.GetValue(slot.morph) as SkinnedMeshRenderer;
            return renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy ? renderer : null;
        }

        private static TBodySkin GetVisibleLayer(Maid maid, MPN category)
        {
            var slot = maid.body0.GetSlot((int)Slots[category]);
            return slot?.obj != null && slot.boVisible && slot.m_ParentMPN == category &&
                ReferenceEquals(slot.m_mp, maid.GetProp(category)) ? slot : null;
        }

        private void RenderOutfit(Maid maid, MPN category, ClothingMasks masks, ref Dictionary<MPN, OutfitState> activeOutfits)
        {
            var outfit = GetRenderOutfit(maid, category);
            var materials = outfit?.Model == null ? null : FindMaterials(maid, outfit.Model);
            bool canRender = outfit != null && (outfit.Indices == null || materials != null);
            int fabric = canRender ? ReadOpacity(maid, outfit, outfit.Tag) : 100;
            int sheer = !canRender || outfit.SheerTag == null ? 100 : ReadOpacity(maid, outfit, outfit.SheerTag);
            Span<int> regions = stackalloc int[OpacityRegionProfiles.Names.Length];
            regions.Fill(100);
            bool adjustedRegions = false;
            uint hiddenRegions = 0;
            if (canRender)
            {
                foreach (int channel in outfit.GetAvailableRegions())
                {
                    regions[channel] = ReadOpacity(maid, outfit, outfit.RegionTags[channel]);
                    adjustedRegions |= regions[channel] != 100;
                    if (ReadHidden(maid, outfit, channel))
                        hiddenRegions |= 1u << channel;
                }
            }
            bool needsAdjustment = fabric != 100 || sheer != 100 || adjustedRegions || hiddenRegions != 0;
            OutfitState active = null;
            activeOutfits?.TryGetValue(category, out active);
            if (active != null && (!needsAdjustment || active.Outfit != outfit))
            {
                active.Restore();
                activeOutfits.Remove(category);
                active = null;
            }

            if (!needsAdjustment)
                return;
            if (active == null)
            {
                active = new OutfitState(outfit);
                activeOutfits = activeOutfits ?? states.GetValue(maid, _ => new Dictionary<MPN, OutfitState>());
                activeOutfits.Add(category, active);
            }

            active.CurrentMaterials.Clear();
            active.CurrentRegions.Clear();
            active.CurrentMeshes.Clear();
            if (outfit.Indices == null)
                RenderBatchMaterials(maid, active, category, fabric, adjustedRegions, regions, hiddenRegions, masks);
            else
                RenderSelectedMaterials(maid, active, materials, fabric, sheer, adjustedRegions, regions, hiddenRegions, masks);
            active.RestoreUnusedMaterials();
        }

        private void RenderBatchMaterials(Maid maid, OutfitState active, MPN category, int opacity,
            bool adjustRegions, ReadOnlySpan<int> regions, uint hiddenRegions, ClothingMasks masks)
        {
            var slots = maid.body0.goSlot;
            if (slots == null)
                return;
            var prop = maid.GetProp(category);
            for (int slotIndex = 0; slotIndex < slots.Count; slotIndex++)
            {
                for (int child = 0; child < slots.CountChildren(slotIndex); child++)
                {
                    var slot = slots[slotIndex, child];
                    if (slot?.obj == null || slot.m_ParentMPN != category || !ReferenceEquals(slot.m_mp, prop))
                        continue;
                    var materials = slot.MaterialMgr;
                    if (materials == null)
                        continue;
                    bool regionModel = string.Equals(slot.m_strModelFileName,
                        active.Outfit.RegionModel, StringComparison.OrdinalIgnoreCase);
                    if (regionModel)
                        ApplyHiddenMesh(active, slot, hiddenRegions);
                    int count = materials.GetMaterialCount();
                    bool transparent = false;
                    for (int index = 0; index < count; index++)
                    {
                        var material = materials.GetMaterial(index);
                        bool blended = regionModel && adjustRegions && ApplyRegions(maid, active, material, index, regions);
                        transparent |= RenderMaterial(active, material, opacity, blended);
                    }
                    if (transparent)
                        masks.Track(slot);
                }
            }
        }

        private void RenderSelectedMaterials(Maid maid, OutfitState active, MaterialMgr materials, int fabric,
            int sheer, bool adjustRegions, ReadOnlySpan<int> regions, uint hiddenRegions, ClothingMasks masks)
        {
            int count = materials.GetMaterialCount();
            bool transparent = false;
            var slot = maid.body0.GetSlot((int)TBody.SlotID.wear);
            if (string.Equals(slot?.m_strModelFileName, active.Outfit.RegionModel, StringComparison.OrdinalIgnoreCase))
                ApplyHiddenMesh(active, slot, hiddenRegions);
            for (int index = 0; index < count; index++)
            {
                var material = materials.GetMaterial(index);
                bool blended = adjustRegions && ApplyRegions(maid, active, material, index, regions);
                int opacity = active.Outfit.Indices.Contains(index) ? fabric :
                    active.Outfit.SheerTag != null && index == SheerMaterial ? sheer : 100;
                transparent |= RenderMaterial(active, material, opacity, blended);
            }
            if (transparent)
                masks.Track(slot);
        }

        private bool ApplyRegions(Maid maid, OutfitState active, UnityEngine.Material material, int index,
            ReadOnlySpan<int> values)
        {
            var binding = active.Outfit.GetRegionBinding(index);
            if (binding == null || !FabricState.Supports(material) || !binding.HasAdjustment(values))
                return false;

            active.CurrentRegions.Add(material);
            if (!active.Regions.TryGetValue(material, out var region))
            {
                region = new RegionState(binding, material);
                active.Regions.Add(material, region);
            }
            else if (region.Binding != binding)
            {
                region.Textures.Restore();
                region = new RegionState(binding, material);
                active.Regions[material] = region;
            }
            if (region.OpacityFailed)
                return false;
            try
            {
                return region.Textures.Apply(values,
                    colorRevisions.GetValue(maid.body0, _ => new ColorRevision()).Value);
            }
            catch (Exception error)
            {
                region.Textures.Restore();
                region.OpacityFailed = true;
                Logger.LogWarning($"Region opacity could not be applied with {string.Join("&", binding.Masks)}: {error.Message}");
                return false;
            }
        }

        private static bool RenderMaterial(OutfitState active, UnityEngine.Material material, int opacity, bool forceBlend = false)
        {
            if ((opacity == 100 && !forceBlend) || !FabricState.Supports(material))
                return false;
            if (!active.CurrentMaterials.Add(material))
                return true;

            if (!active.Materials.TryGetValue(material, out var state) || !state.MatchesShader)
            {
                state = new FabricState(material);
                active.Materials[material] = state;
            }
            state.Apply(opacity / 100f);
            return true;
        }

#if KCES2
        private static bool CheckSourceVisibility(Menu menu)
        {
            return !plugin.outfits.TryGetValue(menu.id, out var outfit) ||
                ClientBridgeData.sessionData?.hideMenuFileIds?.Contains(outfit.SourceId) != true;
        }

        private static void ObserveEditor(SceneKCES2EditManager __instance) => plugin.RefreshPanel(__instance);

        private static void ObserveItemSelection(ASubCategoryItemComponent __instance)
        {
            var category = SceneKCES2EditManager.Instance?.EditUIItemManager?.CategoryPanelManager?.CurrentSubCategory;
            if (category?.CategoryItem?.Contains(__instance) != true || !Slots.ContainsKey(GetListCategory(__instance)))
                return;
            plugin.currentCategory = category;
            plugin.lastSelectedList = __instance;
        }

        private static MPN GetListCategory(ASubCategoryItemComponent component)
        {
            if (component is KCES2EditItemListController items && items != null && items.IsInitialized)
                return items.LoadMpn;
            if (component is AKCES2EditSlotItemListControllerBase slots && slots != null && slots.IsInitialized)
                return slots.LoadMpn;
            return MPN.null_mpn;
        }

        private void UpdateOutfitSelection(SceneKCES2EditManager scene)
        {
            var category = scene.EditUIItemManager?.CategoryPanelManager?.CurrentSubCategory;
            if (category != currentCategory)
            {
                currentCategory = category;
                lastSelectedList = null;
            }

            activeCategories.Clear();
            if (category?.CategoryItem != null)
            {
                foreach (var component in category.CategoryItem)
                {
                    MPN mpn = GetListCategory(component);
                    if (Slots.ContainsKey(mpn) && !activeCategories.Contains(mpn))
                        activeCategories.Add(mpn);
                }
            }

            equippedOutfits.Clear();
            foreach (MPN mpn in Slots.Keys)
            {
                if (activeCategories.Count > 0 && !activeCategories.Contains(mpn))
                    continue;
                var equipped = GetEquippedOutfit(scene.maid, mpn);
                if (equipped != null)
                    equippedOutfits.Add(equipped);
            }

            MPN selectedCategory = GetListCategory(lastSelectedList);
            if (activeCategories.Contains(selectedCategory))
                selectedOutfit = GetEquippedOutfit(scene.maid, selectedCategory);
            else if (!equippedOutfits.Contains(selectedOutfit))
                selectedOutfit = equippedOutfits.Count == 0 ? null : equippedOutfits[0];
        }

        private void RefreshPanel(SceneKCES2EditManager scene)
        {
            if (editor != scene)
            {
                if (panel != null)
                    Destroy(panel);
                panel = null;
                editor = scene;
                selectedOutfit = null;
                currentCategory = null;
                lastSelectedList = null;
            }

            UpdateOutfitSelection(scene);
            var outfit = selectedOutfit;
            bool canShow = !scene.IsNoUI && !scene.IsHairMakeMode && outfit != null;
            if (canShow && toggleKey.Value != KeyCode.None && Input.GetKeyDown(toggleKey.Value))
                panelRequested = !panelRequested;
            bool visible = canShow && panelRequested;
            if (panel == null)
            {
                if (!visible)
                    return;
                CreatePanel(scene);
            }

            if (panel.activeSelf != visible)
                panel.SetActive(visible);
            if (!visible)
                return;

            bool layered = outfit.SheerTag != null;
            var available = outfit.GetAvailableRegions();
            if (displayedOutfit != outfit)
            {
                displayedOutfit = outfit;
                regionPage = 0;
            }
            int regionOffset = regionPage * RegionsPerPage;
            int regionCount = Math.Min(available.Length - regionOffset, RegionsPerPage);
            bool showPager = available.Length > RegionsPerPage;
            bool canChooseOutfit = lastSelectedList == null && equippedOutfits.Count > 1;
            if (sheerRow.Root.activeSelf != layered)
                sheerRow.Root.SetActive(layered);
            for (int index = 0; index < regionRows.Length; index++)
            {
                bool showRegion = index < regionCount;
                if (regionRows[index].Root.activeSelf != showRegion)
                    regionRows[index].Root.SetActive(showRegion);
            }
            float height = 108f + 46f * (regionCount + (layered ? 1 : 0)) + (showPager ? 28f : 0f);
            if (background.sizeDelta.y != height)
            {
                background.sizeDelta = new Vector2(236f, height);
                ((RectTransform)outfitSelector.transform).anchoredPosition = new Vector2(0f, height - 38f);
                ((RectTransform)regionPager.transform).anchoredPosition = new Vector2(0f, height - 66f);
            }
            outfitSelector.interactable = canChooseOutfit;
            outfitLabel.text = canChooseOutfit ? $"{outfit.Name}  ▸" : outfit.Name;
            regionPager.gameObject.SetActive(showPager);
            if (showPager)
                regionPageLabel.text = $"Color parts {regionPage + 1}/{(available.Length + RegionsPerPage - 1) / RegionsPerPage}  ›";

            int fabric = ReadOpacity(scene.maid, outfit, outfit.Tag);
            fabricRow.Show(fabric, layered ? "Fabric" : regionCount > 0 ? "Overall" : "Opacity");
            if (layered)
                sheerRow.Show(ReadOpacity(scene.maid, outfit, outfit.SheerTag), "Sheer layer");
            for (int index = 0; index < regionCount; index++)
            {
                int channel = available[regionOffset + index];
                var row = regionRows[index];
                ((RectTransform)row.Root.transform).anchoredPosition = new Vector2(0f, 75f + 46f * (index + (layered ? 1 : 0)));
                bool hidden = ReadHidden(scene.maid, outfit, channel);
                row.Show(ReadOpacity(scene.maid, outfit, outfit.RegionTags[channel]), OpacityRegionProfiles.Names[channel]);
                row.ShowHidden(hidden);
            }
        }

        private void SetOpacity(int opacity, bool sheer, int region = -1)
        {
            var maid = editor.maid;
            var outfit = selectedOutfit;
            if (outfit == null || outfit != GetEquippedOutfit(maid, outfit.Category) || maid.IsAllProcPropBusy)
                return;
            var available = outfit.GetAvailableRegions();
            int regionIndex = regionPage * RegionsPerPage + region;
            string tag = region >= 0 ? (regionIndex < available.Length ? outfit.RegionTags[available[regionIndex]] : null) :
                sheer ? outfit.SheerTag : outfit.Tag;
            if (tag == null)
                return;

            opacity = Mathf.Clamp(opacity, 0, 100);
            if (ReadOpacity(maid, outfit, tag) != opacity)
            {
                maid.SaveMaterialProperty(outfit.Category, Slots[outfit.Category], tag, false, 0, SaveTag, "Int",
                    opacity.ToString(CultureInfo.InvariantCulture));
                if (IsSwimwear(outfit.Category))
                    maid.body0.FixSlotVisibleMask();
            }
        }

        private void SetHidden(bool hidden, int row)
        {
            var maid = editor.maid;
            var outfit = selectedOutfit;
            if (outfit == null || outfit != GetEquippedOutfit(maid, outfit.Category) || maid.IsAllProcPropBusy)
                return;

            var available = outfit.GetAvailableRegions();
            int index = regionPage * RegionsPerPage + row;
            if (index >= available.Length)
                return;
            int channel = available[index];
            if (ReadHidden(maid, outfit, channel) == hidden)
                return;

            maid.SaveMaterialProperty(outfit.Category, Slots[outfit.Category], outfit.HiddenRegionTags[channel],
                false, 0, SaveTag, "Int", hidden ? "1" : "0");
            if (IsSwimwear(outfit.Category))
                maid.body0.FixSlotVisibleMask();
        }

        private void CreatePanel(SceneKCES2EditManager scene)
        {
            panel = new GameObject("MODDEV Clothing Opacity", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(panel, scene.gameObject.scene);
            var canvas = panel.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 501;

            var surface = new GameObject("Panel", typeof(RectTransform), typeof(Image));
            surface.GetComponent<Image>().color = new Color(0.10f, 0.16f, 0.18f, 0.92f);
            Place(surface, panel, new Vector2(0f, 13f), new Vector2(236f, 58f));
            background = (RectTransform)surface.transform;
            background.pivot = new Vector2(0.5f, 0f);
            var selector = DefaultControls.CreateButton(new DefaultControls.Resources());
            selector.name = "Opacity outfit selection";
            outfitSelector = selector.GetComponent<Button>();
            outfitSelector.navigation = new Navigation { mode = Navigation.Mode.None };
            outfitSelector.onClick.AddListener(() =>
            {
                if (equippedOutfits.Count > 1)
                    selectedOutfit = equippedOutfits[(equippedOutfits.IndexOf(selectedOutfit) + 1) % equippedOutfits.Count];
            });
            selector.GetComponent<Image>().color = new Color(0.20f, 0.29f, 0.32f);
            outfitLabel = selector.GetComponentInChildren<Text>();
            outfitLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            outfitLabel.color = Color.white;
            outfitLabel.resizeTextForBestFit = true;
            outfitLabel.resizeTextMinSize = 10;
            outfitLabel.resizeTextMaxSize = 14;
            Place(selector, surface, new Vector2(0f, 42f), new Vector2(214f, 24f));
            var handle = DraggablePanel.CreateHandle(background, outfitLabel.font, PluginName);
            Place(handle, surface, new Vector2(0f, -12f), new Vector2(214f, 18f));
            var dragHandle = (RectTransform)handle.transform;
            dragHandle.anchorMin = dragHandle.anchorMax = new Vector2(0.5f, 1f);
            dragHandle.anchoredPosition = new Vector2(0f, -12f);
            var pager = DefaultControls.CreateButton(new DefaultControls.Resources());
            pager.name = "Opacity region pages";
            regionPager = pager.GetComponent<Button>();
            regionPager.navigation = new Navigation { mode = Navigation.Mode.None };
            regionPager.onClick.AddListener(() =>
            {
                int count = selectedOutfit?.GetAvailableRegions().Length ?? 0;
                if (count > RegionsPerPage)
                    regionPage = (regionPage + 1) % ((count + RegionsPerPage - 1) / RegionsPerPage);
            });
            pager.GetComponent<Image>().color = new Color(0.20f, 0.29f, 0.32f);
            regionPageLabel = pager.GetComponentInChildren<Text>();
            regionPageLabel.font = outfitLabel.font;
            regionPageLabel.color = Color.white;
            Place(pager, surface, new Vector2(0f, 42f), new Vector2(214f, 24f));
            pager.SetActive(false);
            fabricRow = CreateRow(surface, "Fabric", 29f, value => SetOpacity(value, false));
            sheerRow = CreateRow(surface, "Sheer layer", 75f, value => SetOpacity(value, true));
            sheerRow.Root.SetActive(false);
            regionRows = new OpacityRow[RegionsPerPage];
            for (int index = 0; index < regionRows.Length; index++)
            {
                int region = index;
                regionRows[index] = CreateRow(surface, "Color opacity " + (index + 1), 75f + 46f * index,
                    value => SetOpacity(value, false, region), hidden => SetHidden(hidden, region));
                regionRows[index].Root.SetActive(false);
            }
        }

        private static OpacityRow CreateRow(GameObject surface, string name, float offset, Action<int> setOpacity,
            Action<bool> setHidden = null)
        {
            var row = new GameObject(name, typeof(RectTransform));
            Place(row, surface, new Vector2(0f, offset), new Vector2(236f, 46f));

            var heading = new GameObject("Value", typeof(RectTransform), typeof(Text));
            var label = heading.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
            Place(heading, row, new Vector2(0f, 13f), new Vector2(218f, 20f), true);

            var control = DefaultControls.CreateSlider(new DefaultControls.Resources());
            var slider = control.GetComponent<Slider>();
            slider.wholeNumbers = true;
            slider.maxValue = 100;
            float sliderX = setHidden == null ? 0f : -32f;
            float sliderWidth = setHidden == null ? 206f : 142f;
            Place(control, row, new Vector2(sliderX, -10f), new Vector2(sliderWidth, 20f), true);

            SliderDragInput.Attach(slider, setOpacity);
            RegionHideInput hide = null;
            if (setHidden != null)
            {
                var hideControl = new GameObject("Hide region", typeof(RectTransform), typeof(Image), typeof(RegionHideInput));
                hideControl.GetComponent<Image>().color = new Color(0.20f, 0.29f, 0.32f);
                var captionObject = new GameObject("Hide label", typeof(RectTransform), typeof(Text));
                var caption = captionObject.GetComponent<Text>();
                caption.font = label.font;
                caption.color = Color.white;
                caption.alignment = TextAnchor.MiddleCenter;
                caption.raycastTarget = false;
                Place(captionObject, hideControl, Vector2.zero, new Vector2(57f, 22f), true);
                hide = hideControl.GetComponent<RegionHideInput>();
                hide.Caption = caption;
                hide.SetHidden = setHidden;
                hide.Show(false);
                Place(hideControl, row, new Vector2(74f, -10f), new Vector2(57f, 22f), true);
            }
            return new OpacityRow(row, slider, label, hide);
        }

        private sealed class OpacityRow
        {
            private readonly Slider slider;
            private readonly Text label;
            private readonly RegionHideInput hide;
            private string title;

            internal OpacityRow(GameObject root, Slider slider, Text label, RegionHideInput hide)
            {
                Root = root;
                this.slider = slider;
                this.label = label;
                this.hide = hide;
            }

            internal GameObject Root { get; }

            internal void ShowHidden(bool hidden) => hide.Show(hidden);

            internal void Show(int opacity, string heading)
            {
                if (slider.value == opacity && title == heading)
                    return;
                title = heading;
                Root.name = heading;
                slider.SetValueWithoutNotify(opacity);
                label.text = $"{heading} {opacity}%";
            }
        }

        private static void Place(GameObject child, GameObject parent, Vector2 position, Vector2 size, bool center = false)
        {
            var rect = (RectTransform)child.transform;
            rect.SetParent(parent.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, center ? 0.5f : 0f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
#endif

        private sealed class Outfit
        {
            internal Outfit(ulong sourceId, MPN category, string name, string model, string tag, int[] indices,
                bool separateSheer, string regionModel, OpacityRegionProfiles.Binding[] bindings)
            {
                SourceId = sourceId;
                Category = category;
                Name = name;
                Model = model;
                Tag = tag;
                Indices = indices;
                SheerTag = separateSheer ? tag + ".sheer" : null;
                RegionModel = regionModel;
                Bindings = bindings;
                if (bindings != null)
                {
                    RegionTags = new string[OpacityRegionProfiles.Names.Length];
                    HiddenRegionTags = new string[RegionTags.Length];
                    foreach (int channel in bindings.SelectMany(binding => binding.Channels).Where(channel => channel >= 0))
                    {
                        RegionTags[channel] = tag + ".part." + OpacityRegionProfiles.Names[channel];
                        HiddenRegionTags[channel] = RegionTags[channel] + ".hidden";
                    }
                }
            }

            internal ulong SourceId { get; }
            internal MPN Category { get; }
            internal string Name { get; }
            internal string Model { get; }
            internal string Tag { get; }
            internal int[] Indices { get; }
            internal string SheerTag { get; }
            internal string RegionModel { get; }
            internal string[] RegionTags { get; }
            internal string[] HiddenRegionTags { get; }
            internal Dictionary<ulong, Outfit> TemporaryOutfits { get; } = new Dictionary<ulong, Outfit>();
            private OpacityRegionProfiles.Binding[] Bindings { get; }
            private int[] availableRegions;
            private readonly HashSet<int> supportedRegionMaterials = new HashSet<int>();

            internal int[] GetAvailableRegions()
            {
                if (availableRegions != null)
                    return availableRegions;
                availableRegions = Array.Empty<int>();
                if (Bindings == null)
                    return availableRegions;

                var coverage = new bool[RegionTags.Length];
                foreach (var binding in Bindings)
                {
                    try
                    {
                        if (binding.TextureName != null)
                        {
                            var materialCoverage = new bool[coverage.Length];
                            if (!RegionOpacityTextures.CheckCoverage(binding, materialCoverage))
                                continue;
                            foreach (int channel in binding.Channels)
                                if (channel >= 0)
                                    coverage[channel] |= materialCoverage[channel];
                        }
                        else
                        {
                            foreach (int channel in binding.Channels)
                                if (channel >= 0)
                                    coverage[channel] = true;
                        }
                        supportedRegionMaterials.Add(binding.Material);
                    }
                    catch (Exception error)
                    {
                        plugin.Logger.LogWarning($"Region opacity could not be inspected for {Name}, material {binding.Material}: {error.Message}");
                    }
                }
                availableRegions = Enumerable.Range(0, RegionTags.Length)
                    .Where(index => RegionTags[index] != null && coverage[index]).ToArray();
                return availableRegions;
            }

            internal OpacityRegionProfiles.Binding GetRegionBinding(int material)
            {
                if (Bindings != null && supportedRegionMaterials.Contains(material))
                    foreach (var binding in Bindings)
                        if (binding.Material == material)
                            return binding;
                return null;
            }
        }

        private sealed class OutfitState
        {
            internal OutfitState(Outfit outfit) => Outfit = outfit;

            internal Outfit Outfit { get; }
            internal Dictionary<UnityEngine.Material, FabricState> Materials { get; } =
                new Dictionary<UnityEngine.Material, FabricState>();
            internal HashSet<UnityEngine.Material> CurrentMaterials { get; } = new HashSet<UnityEngine.Material>();
            internal Dictionary<UnityEngine.Material, RegionState> Regions { get; } =
                new Dictionary<UnityEngine.Material, RegionState>();
            internal HashSet<UnityEngine.Material> CurrentRegions { get; } = new HashSet<UnityEngine.Material>();
            internal HashSet<TMorphSkin> Meshes { get; } = new HashSet<TMorphSkin>();
            internal HashSet<TMorphSkin> CurrentMeshes { get; } = new HashSet<TMorphSkin>();
            internal Dictionary<TMorphSkin, uint> FailedMeshes { get; } = new Dictionary<TMorphSkin, uint>();
            private readonly List<UnityEngine.Material> unusedMaterials = new List<UnityEngine.Material>();

            internal void RestoreUnusedMaterials()
            {
                Meshes.RemoveWhere(morph =>
                {
                    if (CurrentMeshes.Contains(morph))
                        return false;
                    ReleaseHiddenMesh(morph);
                    return true;
                });
                if (FailedMeshes.Count > 0)
                    foreach (var morph in FailedMeshes.Keys.Where(morph => !CurrentMeshes.Contains(morph)).ToArray())
                        FailedMeshes.Remove(morph);
                unusedMaterials.Clear();
                foreach (var entry in Regions)
                {
                    if (CurrentRegions.Contains(entry.Key))
                        continue;
                    entry.Value.Textures.Restore();
                    unusedMaterials.Add(entry.Key);
                }
                foreach (var material in unusedMaterials)
                    Regions.Remove(material);
                unusedMaterials.Clear();
                foreach (var entry in Materials)
                {
                    if (CurrentMaterials.Contains(entry.Key))
                        continue;
                    entry.Value.Restore();
                    unusedMaterials.Add(entry.Key);
                }
                foreach (var material in unusedMaterials)
                    Materials.Remove(material);
                unusedMaterials.Clear();
            }

            internal void Restore()
            {
                foreach (var morph in Meshes)
                    ReleaseHiddenMesh(morph);
                foreach (var region in Regions.Values)
                    region.Textures.Restore();
                foreach (var state in Materials.Values)
                    state.Restore();
            }
        }

        private sealed class RegionState
        {
            internal RegionState(OpacityRegionProfiles.Binding binding, UnityEngine.Material material)
            {
                Binding = binding;
                Textures = new RegionOpacityTextures(material, binding);
            }

            internal OpacityRegionProfiles.Binding Binding { get; }
            internal RegionOpacityTextures Textures { get; }
            internal bool OpacityFailed { get; set; }
        }

        private sealed class VisibilityChanges
        {
            internal readonly List<(TBodySkin Slot, List<int> Original)> Underwear = new List<(TBodySkin, List<int>)>();
            internal readonly List<(List<int> Masks, int Slot)> Swimwear = new List<(List<int>, int)>();
        }

        private readonly struct SkinMaskSource
        {
            internal SkinMaskSource(TBody body, PropBase prop, Menu menu)
            {
                Body = body;
                Prop = prop;
                Menu = menu;
            }

            internal TBody Body { get; }
            internal PropBase Prop { get; }
            internal Menu Menu { get; }
            internal ulong MenuId => Menu?.id ?? 0;
        }

        private sealed class ClothingMasks
        {
            internal Dictionary<TBodySkin, List<int>> Active { get; private set; } = new Dictionary<TBodySkin, List<int>>();
            internal Dictionary<TBodySkin, List<int>> Next { get; private set; } = new Dictionary<TBodySkin, List<int>>();

            internal void Track(TBodySkin slot) => Next[slot] = slot.listMaskSlot;

            internal bool IsTransparent(SkinMaskSource source)
            {
                ulong equipped = source.Prop is MaidProp prop && prop.nTempFileNameRID != 0
                    ? prop.nTempFileNameRID : source.Prop.nFileNameRID;
                if (equipped != source.MenuId)
                    return false;

                foreach (var entry in Active)
                {
                    var slot = entry.Key;
                    if (ReferenceEquals(slot.m_mp, source.Prop) && slot.obj != null &&
                        ReferenceEquals(slot.listMaskSlot, entry.Value))
                        return true;
                }
                return false;
            }

            internal bool ApplyChanges()
            {
                if (Active.Count == Next.Count &&
                    Next.All(entry => Active.TryGetValue(entry.Key, out var list) && ReferenceEquals(list, entry.Value)))
                    return false;

                var previous = Active;
                Active = Next;
                Next = previous;
                return true;
            }
        }

        private sealed class ColorRevision
        {
            internal uint Value;
        }

        private sealed class GarmentLayerOrder
        {
            private const int MaxRenderQueue = 5000;
            private static readonly Func<UnityEngine.Material, int> GetRawQueue =
                (Func<UnityEngine.Material, int>)typeof(UnityEngine.Material)
                    .GetProperty("rawRenderQueue", BindingFlags.Instance | BindingFlags.NonPublic).GetGetMethod(true)
                    .CreateDelegate(typeof(Func<UnityEngine.Material, int>));

            private readonly List<UnityEngine.Material> innerMaterials = new List<UnityEngine.Material>();
            private readonly List<UnityEngine.Material> outerMaterials = new List<UnityEngine.Material>();
            private readonly List<LayerMaterial> changes = new List<LayerMaterial>();

            internal bool Apply(MaterialMgr inner, MaterialMgr outer)
            {
                innerMaterials.Clear();
                outerMaterials.Clear();
                if (!CollectMaterials(inner, innerMaterials) || !CollectMaterials(outer, outerMaterials) ||
                    outerMaterials.Any(innerMaterials.Contains))
                    return false;

                int innerQueue = (int)RenderQueue.Transparent;
                int lastInner = innerQueue;
                foreach (var material in innerMaterials)
                    lastInner = Math.Max(lastInner, material.renderQueue);
                if (lastInner >= MaxRenderQueue)
                    return false;

                // The inner garment must not depth-occlude the later outer pass. The normal depth test
                // still applies to both layers, so the rest of the opaque scene can occlude them.
                foreach (var material in innerMaterials)
                    ApplyMaterial(material, Math.Max(material.renderQueue, innerQueue), suppressDepthWrite: true);
                foreach (var material in outerMaterials)
                    ApplyMaterial(material, Math.Max(material.renderQueue, lastInner + 1), suppressDepthWrite: false);
                return true;
            }

            private static bool CollectMaterials(MaterialMgr manager, List<UnityEngine.Material> materials)
            {
                int count = manager.GetMaterialCount();
                for (int index = 0; index < count; index++)
                {
                    var material = manager.GetMaterial(index);
                    if (!FabricState.Supports(material))
                        return false;
                    if (!materials.Contains(material))
                        materials.Add(material);
                }
                return materials.Count > 0;
            }

            private void ApplyMaterial(UnityEngine.Material material, int renderQueue, bool suppressDepthWrite)
            {
                bool changeQueue = material.renderQueue != renderQueue;
                float depthWrite = material.GetFloat(DepthWrite);
                bool changeDepth = suppressDepthWrite && depthWrite != 0f;
                if (!changeQueue && !changeDepth)
                    return;

                changes.Add(new LayerMaterial(material, changeQueue ? GetRawQueue(material) : (int?)null,
                    renderQueue, changeDepth ? depthWrite : (float?)null));
                if (changeQueue)
                    material.renderQueue = renderQueue;
                if (changeDepth)
                    material.SetFloat(DepthWrite, 0f);
            }

            internal void Restore()
            {
                for (int index = changes.Count - 1; index >= 0; index--)
                    changes[index].Restore();
                changes.Clear();
                innerMaterials.Clear();
                outerMaterials.Clear();
            }

            private readonly struct LayerMaterial
            {
                private readonly UnityEngine.Material material;
                private readonly Shader shader;
                private readonly int? originalQueue;
                private readonly int appliedQueue;
                private readonly float? originalDepthWrite;

                internal LayerMaterial(UnityEngine.Material material, int? originalQueue, int appliedQueue,
                    float? originalDepthWrite)
                {
                    this.material = material;
                    shader = material.shader;
                    this.originalQueue = originalQueue;
                    this.appliedQueue = appliedQueue;
                    this.originalDepthWrite = originalDepthWrite;
                }

                internal void Restore()
                {
                    if (material == null || material.shader != shader)
                        return;
                    if (originalQueue.HasValue && GetRawQueue(material) == appliedQueue)
                        material.renderQueue = originalQueue.Value;
                    if (originalDepthWrite.HasValue && material.GetFloat(DepthWrite) == 0f)
                        material.SetFloat(DepthWrite, originalDepthWrite.Value);
                }
            }
        }

        private sealed class FabricState
        {
            private readonly Shader shader;
            private readonly string colorProperty;
            private readonly int queue;
            private readonly float sourceBlend;
            private readonly float destinationBlend;
            private readonly float depthWrite;
            private readonly bool premultiply;
            private float baseAlpha;
            private float? writtenAlpha;

            internal FabricState(UnityEngine.Material material)
            {
                Material = material;
                shader = material.shader;
                colorProperty = material.HasColor(GameColor) ? GameColor : BaseColor;
                queue = material.renderQueue;
                sourceBlend = material.GetFloat(SourceBlend);
                destinationBlend = material.GetFloat(DestinationBlend);
                depthWrite = material.GetFloat(DepthWrite);
                premultiply = material.IsKeywordEnabled(Premultiply);
            }

            internal UnityEngine.Material Material { get; }
            internal bool MatchesShader => Material != null && Material.shader == shader;

            internal static bool Supports(UnityEngine.Material material) =>
                material != null && material.shader != null &&
                (material.shader.name == "MyURP/MyURPShader" || material.shader.name == "MyURP/MyURPOutlineShader") &&
                (material.HasColor(GameColor) || material.HasColor(BaseColor)) && material.HasFloat(SourceBlend) &&
                material.HasFloat(DestinationBlend) && material.HasFloat(DepthWrite);

            internal void Apply(float opacity)
            {
                var color = Material.GetColor(colorProperty);
                if (!writtenAlpha.HasValue || color.a != writtenAlpha.Value)
                    baseAlpha = color.a;

                color.a = baseAlpha * opacity;
                if (Material.GetFloat(SourceBlend) != (float)BlendMode.SrcAlpha ||
                    Material.GetFloat(DestinationBlend) != (float)BlendMode.OneMinusSrcAlpha ||
                    Material.GetFloat(DepthWrite) != 0 || Material.IsKeywordEnabled(Premultiply))
                    MaterialConverterURP.SetMaterialBlendType(Material, MaterialConverterURP.BlendType.Alpha);
                if (Material.renderQueue < (int)RenderQueue.Transparent)
                    Material.renderQueue = (int)RenderQueue.Transparent;

                Material.SetColor(colorProperty, color);
                writtenAlpha = color.a;
            }

            internal void Restore()
            {
                if (!MatchesShader)
                    return;

                var color = Material.GetColor(colorProperty);
                if (color.a == writtenAlpha)
                {
                    color.a = baseAlpha;
                    Material.SetColor(colorProperty, color);
                }
                Material.renderQueue = queue;
                Material.SetFloat(SourceBlend, sourceBlend);
                Material.SetFloat(DestinationBlend, destinationBlend);
                Material.SetFloat(DepthWrite, depthWrite);
                if (premultiply)
                    Material.EnableKeyword(Premultiply);
                else
                    Material.DisableKeyword(Premultiply);
            }
        }
    }

#if KCES2
    internal sealed class RegionHideInput : MonoBehaviour, IPointerDownHandler
    {
        internal Text Caption { private get; set; }
        internal Action<bool> SetHidden { private get; set; }
        private bool hidden;

        internal void Show(bool value)
        {
            hidden = value;
            Caption.text = value ? "[x] Hide" : "[ ] Hide";
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                SetHidden(!hidden);
        }
    }

#endif
}
