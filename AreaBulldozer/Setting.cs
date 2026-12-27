using Colossal.IO.AssetDatabase;
using Game.Input;
using Game.Modding;
using Game.Settings;

namespace AreaBulldozer
{
    public enum AreaBulldozerHeightFilter
    {
        All = 0,
        AboveGround = 1,
        BelowGround = 2
    }

    public enum AreaBulldozerTreeAgeFilter
    {
        All = 0,
        Sapling = 1,
        Young = 2,
        Mature = 3,
        Elderly = 4,
        Dead = 5
    }

    public enum AreaBulldozerBuildingConditionFilter
    {
        All = 0,
        Abandoned = 1,
        Destroyed = 2,
        Condemned = 3
    }

    public enum AreaBulldozerLauncherMode
    {
        Standalone = 0,
        VanillaBulldozer = 1,
        UniversalModMenu = 2
    }

    public enum AreaBulldozerSelectionShape
    {
        Circle = 0,
        Square = 1,
        Triangle = 2,

        LegacyLine = 3,
        Polyline = 4
    }

    [FileLocation(nameof(AreaBulldozer))]
    [SettingsUIGroupOrder(
        kToolGroup,
        kSubObjectGroup,
        kKeybindingGroup,
        kAboutGroup)]
    [SettingsUIShowGroupName(
        kToolGroup,
        kSubObjectGroup,
        kKeybindingGroup,
        kAboutGroup)]
    [SettingsUIKeyboardAction(
        Mod.ActivateToolActionName,
        ActionType.Button,
        usages: new string[]
        {
            Usages.kMenuUsage,
            "AreaBulldozerUsage"
        },
        interactions: new string[]
        {
            "UIButton"
        })]
    public class Setting : ModSetting
    {
        public const string kSection = "Main";

        public const string kFilterGroup = "Filters";
        public const string kStaticCategoryGroup = "StaticCategories";
        public const string kSubObjectGroup = "SubObjects";
        public const string kToolGroup = "Tool";
        public const string kKeybindingGroup = "KeyBinding";
        public const string kAboutGroup = "About";

        private AreaBulldozerLauncherMode m_LauncherMode;

        public Setting(IMod mod)
            : base(mod)
        {
            SetDefaults();
        }

        // Session-only working selection. CustomFilterProfiles stores explicit snapshots.
        [Colossal.Json.Exclude]
        [SettingsUIHidden]
        public bool AssetFilterEnabled { get; set; }

        // Session-only: true protects the listed assets instead of deleting only them.
        [Colossal.Json.Exclude]
        [SettingsUIHidden]
        public bool AssetFilterExclude { get; set; }

        [Colossal.Json.Exclude]
        [SettingsUIHidden]
        public string AssetFilterPrefabs { get; set; } = "";

        [SettingsUIHidden]
        public string CustomFilterProfiles { get; set; } = "";

        [SettingsUISection(kSection, kToolGroup)]
        public bool UseFilterProfiles { get; set; }

        // Takes effect with the next city load.
        [SettingsUISection(kSection, kToolGroup)]
        public bool PrebuildIndexOnLoad { get; set; }

        [SettingsUIHidden]
        public AreaBulldozerHeightFilter HeightFilter { get; set; }

        [SettingsUIHidden]
        public bool DeleteTrees { get; set; }

        [SettingsUIHidden]
        public AreaBulldozerTreeAgeFilter TreeAgeFilter { get; set; }

        // Share of the selected vegetation that is removed (10-100 %).
        [SettingsUIHidden]
        public int VegetationThinning { get; set; } = 100;

        [SettingsUIHidden]
        public bool DeleteMissingAssets { get; set; }

        [SettingsUIHidden]
        public bool DeleteSubElements { get; set; }

        [SettingsUIHidden]
        public bool IncludeOverriddenVegetation { get; set; }

        // Session-only, works with IncludeOverriddenVegetation: select hidden vegetation only.
        [Colossal.Json.Exclude]
        [SettingsUIHidden]
        public bool OnlyOverriddenVegetation { get; set; }

        [SettingsUIHidden]
        public bool DeleteBuildings { get; set; }

        [SettingsUIHidden]
        public AreaBulldozerBuildingConditionFilter BuildingConditionFilter { get; set; }

        [SettingsUIHidden]
        public bool DeleteCars { get; set; }

        [SettingsUIHidden]
        public bool DeleteRoads { get; set; }

        [SettingsUIHidden]
        public bool DeletePaths { get; set; }

        [SettingsUIHidden]
        public bool DeleteRailways { get; set; }

        [SettingsUIHidden]
        public bool DeleteUtilities { get; set; }

        [SettingsUIHidden]
        public bool DeleteSurfaces { get; set; }

        [SettingsUIHidden]
        public bool DeleteStaticObjects { get; set; }

        [SettingsUIHidden]
        public bool DeleteGeneralProps { get; set; }

        [SettingsUIHidden]
        public bool LooseGeneralPropsOnly { get; set; }

        [SettingsUIHidden]
        public bool DeleteStreetLights { get; set; }

        [SettingsUIHidden]
        public bool DeleteQuantityObjects { get; set; }

        [SettingsUIHidden]
        public bool DeleteBrandingObjects { get; set; }

        [SettingsUIHidden]
        public bool DeleteActivityLocations { get; set; }

        [SettingsUIHidden]
        public bool DeleteSpawnLocations { get; set; }

        [SettingsUIHidden]
        public bool DeleteMarkerNetworks { get; set; }

        [SettingsUIHidden]
        public bool DimMarkerBackground { get; set; }

        [SettingsUISlider(
            min = 10,
            max = 70,
            step = 5)]
        [SettingsUISection(kSection, kToolGroup)]
        public int MarkerBackgroundDarkness { get; set; }

        [SettingsUISection(kSection, kSubObjectGroup)]
        public bool DeleteBuildingSubObjects { get; set; }

        [SettingsUISection(kSection, kSubObjectGroup)]
        public bool ProtectAssetVegetation { get; set; }

        [SettingsUISection(kSection, kSubObjectGroup)]
        public bool DeleteNetworkSubObjects { get; set; }

        [SettingsUISection(kSection, kSubObjectGroup)]
        public bool ProtectOwnedObjects { get; set; }

        [SettingsUIHidden]
        public AreaBulldozerSelectionShape SelectionShape { get; set; }

        [SettingsUIHidden]
        public bool UseSquareBrush { get; set; }

        [SettingsUIHidden]
        public int BrushRadius { get; set; }

        [SettingsUIHidden]
        public int LineWidth { get; set; }

        [SettingsUIHidden]
        public bool UseCurvedPolyline { get; set; }

        [SettingsUIHidden]
        public int PolylineRounding { get; set; }

        [SettingsUISlider(
            min = 10,
            max = 150,
            step = 5)]
        [SettingsUISection(kSection, kToolGroup)]
        public int SelectionLineThickness { get; set; }

        // Status line parts; set in the tool's options window.
        [SettingsUIHidden]
        public bool ShowStatusSelected { get; set; } = true;

        [SettingsUIHidden]
        public bool ShowStatusUndo { get; set; } = true;

        [SettingsUIHidden]
        public bool ShowStatusHidden { get; set; } = true;

        internal const int UIScaleMin = 75;
        internal const int UIScaleMax = 150;
        internal const int UIScaleStep = 5;

        [SettingsUISlider(
            min = UIScaleMin,
            max = UIScaleMax,
            step = UIScaleStep)]
        [SettingsUISection(kSection, kToolGroup)]
        public int UIScale { get; set; }

        [SettingsUIHidden]
        public bool UseCompactToolPanel { get; set; }

        [SettingsUISection(kSection, kToolGroup)]
        public AreaBulldozerLauncherMode LauncherMode
        {
            get =>
                UseUniversalModMenu
                    ? AreaBulldozerLauncherMode.UniversalModMenu
                    : m_LauncherMode;
            set
            {
                m_LauncherMode = value;

                // Compatibility with the former boolean option.
                UseUniversalModMenu = false;
            }
        }

        // Old setting from previous versions.
        [SettingsUIHidden]
        public bool UseUniversalModMenu { get; set; }

        [SettingsUISection(kSection, kToolGroup)]
        public bool LauncherButtonMovable { get; set; }

        [SettingsUIHidden]
        public int LauncherPositionX { get; set; }

        [SettingsUIHidden]
        public int LauncherPositionY { get; set; }

        [SettingsUISection(kSection, kToolGroup)]
        public bool ResetLauncherPosition
        {
            set
            {
                LauncherPositionX = 54;
                LauncherPositionY = 8;

                Mod.LogDiagnosticInfo(
                    "Resetting Area Bulldozer launcher position.");
            }
        }

        [SettingsUISection(kSection, kSubObjectGroup)]
        public bool ConfirmLargeSelection { get; set; }

        [SettingsUISlider(min = 1, max = 50, step = 1)]
        [SettingsUISection(kSection, kSubObjectGroup)]
        public int UndoLimit { get; set; } = 5;

        [SettingsUISlider(
            min = 50,
            max = 2000,
            step = 10)]
        [SettingsUISection(kSection, kSubObjectGroup)]
        public int LargeSelectionThreshold { get; set; }

        [SettingsUIHidden]
        public int SelectionColorRed { get; set; }

        [SettingsUIHidden]
        public int SelectionColorGreen { get; set; }

        [SettingsUIHidden]
        public int SelectionColorBlue { get; set; }

        [SettingsUIHidden]
        public int ConfirmationColorRed { get; set; }

        [SettingsUIHidden]
        public int ConfirmationColorGreen { get; set; }

        [SettingsUIHidden]
        public int ConfirmationColorBlue { get; set; }

        [SettingsUIHidden]
        public int InvalidPolygonColorRed { get; set; }

        [SettingsUIHidden]
        public int InvalidPolygonColorGreen { get; set; }

        [SettingsUIHidden]
        public int InvalidPolygonColorBlue { get; set; }

        [SettingsUIHidden]
        public int DeleteColorRed { get; set; }

        [SettingsUIHidden]
        public int DeleteColorGreen { get; set; }

        [SettingsUIHidden]
        public int DeleteColorBlue { get; set; }

        [SettingsUIHidden]
        public int UndergroundColorRed { get; set; }

        [SettingsUIHidden]
        public int UndergroundColorGreen { get; set; }

        [SettingsUIHidden]
        public int UndergroundColorBlue { get; set; }

        [SettingsUIHidden]
        public int SurfaceColorRed { get; set; }

        [SettingsUIHidden]
        public int SurfaceColorGreen { get; set; }

        [SettingsUIHidden]
        public int SurfaceColorBlue { get; set; }

        [SettingsUIHidden]
        public int ColorEditorPositionX { get; set; }

        [SettingsUIHidden]
        public int ColorEditorPositionY { get; set; }

        [SettingsUIKeyboardBinding(
            BindingKeyboard.B,
            Mod.ActivateToolActionName,
            shift: true)]
        [SettingsUISection(kSection, kKeybindingGroup)]
        public ProxyBinding ActivateToolBinding { get; set; }

        [SettingsUISection(kSection, kKeybindingGroup)]
        public bool ResetBindings
        {
            set
            {
                Mod.LogDiagnosticInfo(
                    "Resetting Area Bulldozer key bindings.");

                ResetKeyBindings();
            }
        }

        [SettingsUISection(kSection, kAboutGroup)]
        public bool EnableDiagnosticLogging { get; set; }

        [SettingsUISection(kSection, kAboutGroup)]
        public string Version => Mod.ModVersion;

        public override void SetDefaults()
        {
            AssetFilterEnabled = false;
            AssetFilterExclude = false;
            AssetFilterPrefabs = "";
            HeightFilter = AreaBulldozerHeightFilter.All;
            DeleteTrees = true;
            TreeAgeFilter = AreaBulldozerTreeAgeFilter.All;
            VegetationThinning = 100;
            DeleteMissingAssets = false;
            DeleteSubElements = false;
            IncludeOverriddenVegetation = false;
            OnlyOverriddenVegetation = false;
            DeleteBuildings = false;
            BuildingConditionFilter = AreaBulldozerBuildingConditionFilter.All;
            DeleteCars = false;
            DeleteRoads = false;
            DeletePaths = false;
            DeleteRailways = false;
            DeleteUtilities = false;
            DeleteSurfaces = false;
            DeleteStaticObjects = false;

            DeleteGeneralProps = true;
            LooseGeneralPropsOnly = false;
            DeleteStreetLights = true;
            DeleteQuantityObjects = true;
            DeleteBrandingObjects = true;

            DeleteActivityLocations = false;
            DeleteSpawnLocations = false;
            DeleteMarkerNetworks = false;

            DimMarkerBackground = true;
            MarkerBackgroundDarkness = 40;

            DeleteBuildingSubObjects = false;
            ProtectAssetVegetation = true;
            DeleteNetworkSubObjects = false;
            ProtectOwnedObjects = true;

            SelectionShape = AreaBulldozerSelectionShape.Circle;
            UseSquareBrush = false;
            BrushRadius = 30;
            LineWidth = 10;
            UseCurvedPolyline = false;
            PolylineRounding = 50;

            SelectionLineThickness = 65;
            ShowStatusSelected = true;
            ShowStatusUndo = true;
            ShowStatusHidden = true;

            UIScale = 100;
            UseCompactToolPanel = false;
            UseFilterProfiles = true;
            PrebuildIndexOnLoad = true;

            LauncherMode = AreaBulldozerLauncherMode.Standalone;
            UseUniversalModMenu = false;

            LauncherButtonMovable = false;
            LauncherPositionX = 54;
            LauncherPositionY = 8;

            ColorEditorPositionX = -1;
            ColorEditorPositionY = -1;

            ConfirmLargeSelection = true;
            LargeSelectionThreshold = 250;
            UndoLimit = 5;

            ResetColorsToDefaults();

            // Info/diagnostic logging is deliberately disabled by default.
            // Warnings and errors are always written.
            EnableDiagnosticLogging = false;
        }

        public void ResetColorsToDefaults()
        {
            SelectionColorRed = 255;
            SelectionColorGreen = 64;
            SelectionColorBlue = 26;

            ConfirmationColorRed = 255;
            ConfirmationColorGreen = 217;
            ConfirmationColorBlue = 26;

            InvalidPolygonColorRed = 231;
            InvalidPolygonColorGreen = 76;
            InvalidPolygonColorBlue = 255;

            DeleteColorRed = 31;
            DeleteColorGreen = 242;
            DeleteColorBlue = 56;

            UndergroundColorRed = 179;
            UndergroundColorGreen = 179;
            UndergroundColorBlue = 179;

            SurfaceColorRed = 20;
            SurfaceColorGreen = 219;
            SurfaceColorBlue = 255;
        }
    }
}
