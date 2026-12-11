using System;

namespace AreaBulldozer.Tools
{


    public readonly struct FilterSnapshot
        : IEquatable<FilterSnapshot>
    {

        public readonly AreaBulldozerHeightFilter HeightFilter;
        public readonly bool AssetFilterEnabled;
        public readonly bool AssetFilterExclude;
        public readonly string AssetFilterPrefabs;

        // Primäre Objektfilter
        public readonly bool DeleteTrees;
        public readonly AreaBulldozerTreeAgeFilter TreeAgeFilter;
        public readonly int VegetationThinning;
        public readonly bool ProtectAssetVegetation;
        public readonly bool DeleteMissingAssets;
        public readonly bool DeleteSubElements;
        public readonly bool IncludeOverriddenVegetation;
        public readonly bool OnlyOverriddenVegetation;
        public readonly bool DeleteBuildings;
        public readonly AreaBulldozerBuildingConditionFilter BuildingConditionFilter;
        public readonly bool DeleteCars;
        public readonly bool DeleteRoads;
        public readonly bool DeletePaths;
        public readonly bool DeleteRailways;
        public readonly bool DeleteUtilities;
        public readonly bool DeleteSurfaces;
        public readonly bool DeleteStaticObjects;

        // Unterkategorien statischer Objekte und Marker
        public readonly bool DeleteGeneralProps;
        public readonly bool LooseGeneralPropsOnly;
        public readonly bool DeleteStreetLights;
        public readonly bool DeleteQuantityObjects;
        public readonly bool DeleteBrandingObjects;
        public readonly bool DeleteActivityLocations;
        public readonly bool DeleteSpawnLocations;
        public readonly bool DeleteMarkerNetworks;


        // Besitz- und Unterobjekt-Sicherheitsregeln
        public readonly bool DeleteBuildingSubObjects;
        public readonly bool DeleteNetworkSubObjects;
        public readonly bool ProtectOwnedObjects;

        private FilterSnapshot(
            Setting settings)
        {
            HeightFilter = settings.HeightFilter;
            AssetFilterEnabled = settings.AssetFilterEnabled;
            AssetFilterExclude = settings.AssetFilterExclude;
            AssetFilterPrefabs = settings.AssetFilterPrefabs ?? "";
            DeleteTrees =
                settings.DeleteTrees;
            TreeAgeFilter = DeleteTrees ? settings.TreeAgeFilter : AreaBulldozerTreeAgeFilter.All;
            VegetationThinning = DeleteTrees ? AreaBulldozerToolSystem.ClampVegetationThinning(settings.VegetationThinning) : 100;
            DeleteMissingAssets = settings.DeleteMissingAssets;
            DeleteSubElements = settings.DeleteSubElements;
            ProtectAssetVegetation = settings.ProtectAssetVegetation;

            IncludeOverriddenVegetation =
                settings.IncludeOverriddenVegetation;
            OnlyOverriddenVegetation =
                settings.IncludeOverriddenVegetation && settings.OnlyOverriddenVegetation;

            DeleteBuildings =
                settings.DeleteBuildings;
            BuildingConditionFilter = DeleteBuildings
                ? settings.BuildingConditionFilter
                : AreaBulldozerBuildingConditionFilter.All;

            DeleteCars = settings.DeleteCars;

            DeleteRoads =
                settings.DeleteRoads;

            DeletePaths =
                settings.DeletePaths;

            DeleteRailways =
                settings.DeleteRailways;

            DeleteUtilities = settings.DeleteUtilities;

            DeleteSurfaces =
                settings.DeleteSurfaces;

            DeleteStaticObjects =
                settings.DeleteStaticObjects;

            DeleteGeneralProps =
                settings.DeleteGeneralProps;
            LooseGeneralPropsOnly = settings.LooseGeneralPropsOnly;

            DeleteStreetLights =
                settings.DeleteStreetLights;

            DeleteQuantityObjects =
                settings.DeleteQuantityObjects;

            DeleteBrandingObjects =
                settings.DeleteBrandingObjects;

            DeleteActivityLocations =
                settings.DeleteActivityLocations;

            DeleteSpawnLocations =
                settings.DeleteSpawnLocations;

            DeleteMarkerNetworks =
                settings.DeleteMarkerNetworks;

            DeleteBuildingSubObjects =
                settings.DeleteBuildingSubObjects;

            DeleteNetworkSubObjects =
                settings.DeleteNetworkSubObjects;

            ProtectOwnedObjects =
                settings.ProtectOwnedObjects;
        }

        public static FilterSnapshot FromSettings(
            Setting settings)
        {
            return settings == null
                ? default
                : new FilterSnapshot(settings);
        }

        public bool HasAnyPrimaryFilter =>
            DeleteMissingAssets ||
            DeleteSubElements ||
            DeleteTrees ||
            DeleteBuildings ||
            DeleteCars ||
            DeleteRoads ||
            DeletePaths ||
            DeleteRailways ||
            DeleteUtilities ||
            DeleteSurfaces ||
            DeleteStaticObjects;

        public bool Equals(
            FilterSnapshot other)
        {
            return
                AssetFilterEnabled == other.AssetFilterEnabled &&
                AssetFilterExclude == other.AssetFilterExclude &&
                string.Equals(AssetFilterPrefabs, other.AssetFilterPrefabs, StringComparison.Ordinal) &&
                HeightFilter == other.HeightFilter &&
                DeleteMissingAssets == other.DeleteMissingAssets &&
                DeleteSubElements == other.DeleteSubElements &&
                DeleteTrees == other.DeleteTrees &&
                TreeAgeFilter == other.TreeAgeFilter &&
                VegetationThinning == other.VegetationThinning &&
                ProtectAssetVegetation == other.ProtectAssetVegetation &&
                IncludeOverriddenVegetation ==
                    other.IncludeOverriddenVegetation &&
                OnlyOverriddenVegetation == other.OnlyOverriddenVegetation &&
                DeleteBuildings == other.DeleteBuildings &&
                BuildingConditionFilter == other.BuildingConditionFilter &&
                DeleteCars == other.DeleteCars &&
                DeleteRoads == other.DeleteRoads &&
                DeletePaths == other.DeletePaths &&
                DeleteRailways == other.DeleteRailways &&
                DeleteUtilities == other.DeleteUtilities &&
                DeleteSurfaces == other.DeleteSurfaces &&
                DeleteStaticObjects == other.DeleteStaticObjects &&
                DeleteGeneralProps == other.DeleteGeneralProps &&
                LooseGeneralPropsOnly == other.LooseGeneralPropsOnly &&
                DeleteStreetLights == other.DeleteStreetLights &&
                DeleteQuantityObjects == other.DeleteQuantityObjects &&
                DeleteBrandingObjects == other.DeleteBrandingObjects &&
                DeleteActivityLocations == other.DeleteActivityLocations &&
                DeleteSpawnLocations == other.DeleteSpawnLocations &&
                DeleteMarkerNetworks == other.DeleteMarkerNetworks &&
                DeleteBuildingSubObjects == other.DeleteBuildingSubObjects &&
                DeleteNetworkSubObjects == other.DeleteNetworkSubObjects &&
                ProtectOwnedObjects == other.ProtectOwnedObjects;
        }

        public override bool Equals(
            object obj)
        {
            return obj is FilterSnapshot other &&
                   Equals(other);
        }

        public override int GetHashCode()
        {
            int hash = ((int)HeightFilter & 3) << 19;
            hash |= DeleteMissingAssets ? 1 << 18 : 0;
            hash |= DeleteSubElements ? 1 << 27 : 0;

            hash |= DeleteTrees ? 1 << 0 : 0;
            hash |= ProtectAssetVegetation ? 1 << 21 : 0;
            hash |= ((int)TreeAgeFilter & 7) << 22;
            hash |= DeleteBuildings ? 1 << 1 : 0;
            hash |= DeleteCars ? 1 << 20 : 0;
            hash |= DeleteRoads ? 1 << 2 : 0;
            hash |= DeletePaths ? 1 << 3 : 0;
            hash |= DeleteRailways ? 1 << 4 : 0;
            hash |= DeleteUtilities ? 1 << 26 : 0;
            hash |= ((int)BuildingConditionFilter & 3) << 28;
            hash |= DeleteSurfaces ? 1 << 5 : 0;
            hash |= DeleteStaticObjects ? 1 << 6 : 0;
            hash |= DeleteGeneralProps ? 1 << 7 : 0;
            hash |= LooseGeneralPropsOnly ? 1 << 25 : 0;
            hash |= DeleteStreetLights ? 1 << 8 : 0;
            hash |= DeleteQuantityObjects ? 1 << 9 : 0;
            hash |= DeleteBrandingObjects ? 1 << 10 : 0;
            hash |= DeleteActivityLocations ? 1 << 11 : 0;
            hash |= DeleteSpawnLocations ? 1 << 12 : 0;
            hash |= DeleteMarkerNetworks ? 1 << 13 : 0;
            hash |= DeleteBuildingSubObjects ? 1 << 14 : 0;
            hash |= DeleteNetworkSubObjects ? 1 << 15 : 0;
            hash |= ProtectOwnedObjects ? 1 << 16 : 0;
            hash |= IncludeOverriddenVegetation ? 1 << 17 : 0;
            hash |= OnlyOverriddenVegetation ? 1 << 30 : 0;

            return unchecked(hash * 397 ^ (AssetFilterEnabled ? 1 : 0) ^ (AssetFilterExclude ? 2 : 0) ^
                (VegetationThinning << 2) ^ (AssetFilterPrefabs?.GetHashCode() ?? 0));
        }

        public static bool operator ==(
            FilterSnapshot left,
            FilterSnapshot right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(
            FilterSnapshot left,
            FilterSnapshot right)
        {
            return !left.Equals(right);
        }
    }
}
