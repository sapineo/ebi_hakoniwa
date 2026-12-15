using System;
using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public enum TerrainType
    {
        Grass = 0,
        Dirt = 1,
        Forest = 2,
        Water = 3,
        Rock = 4,
        Road = 5
    }

    /// <summary>
    /// 4 isometric directions plus 4 cardinal/diagonal slots for future 8-direction expansion.
    /// </summary>
    public enum IsoDirection
    {
        SW = 0,
        SE = 1,
        NW = 2,
        NE = 3,
        S = 4,
        E = 5,
        N = 6,
        W = 7
    }

    public enum ShrimpMotion
    {
        Idle = 0,
        Walk = 1,
        Gather = 2,
        Carry = 3,
        Build = 4,
        Eat = 5,
        Sleep = 6
    }

    public enum BuildingState
    {
        Unbuilt = 0,
        Planned = 1,
        UnderConstruction = 2,
        Completed = 3,
        Active = 4,
        Paused = 5
    }

    public enum FactoryVisualState
    {
        Idle = 0,
        ReceivingMaterials = 1,
        Ready = 2,
        Producing = 3,
        JustCompleted = 4
    }

    public enum WaterwayLayer
    {
        Underground = -1,
        Surface = 0,
        Elevated = 1
    }

    public enum SpeciesRole
    {
        Worker = 0,
        Commander = 1,
        Traffic = 2,
        Mama = 3
    }

    public enum JobType
    {
        Auto = 0,
        Gather = 1,
        Haul = 2,
        Build = 3,
        Process = 4,
        Farm = 5
    }

    public enum ShrimpActivityState
    {
        Idle = 0,
        Wandering = 1,
        MovingToGatherNode = 2,
        GatheringNode = 3,
        MovingToPickup = 4,
        MovingToDeliver = 5,
        MovingToBuildSite = 6,
        Building = 7,
        MovingToProcess = 8,
        Processing = 9,
        MovingToEat = 10,
        Eating = 11,
        MovingToSleep = 12,
        Sleeping = 13,
        MovingToRecreation = 14,
        Recreating = 15,
        Immobilized = 16,
        MovingToSocial = 17,
        OnExpedition = 18
    }

    public enum ExpeditionDirection
    {
        North = 0,
        East = 1,
        South = 2,
        West = 3,
        NorthEast = 4,
        SouthEast = 5,
        SouthWest = 6,
        NorthWest = 7
    }

    public enum ExpeditionScale
    {
        Short = 0,   // 5m
        Medium = 1,  // 30m
        Long = 2     // 2h
    }

    public enum SocialActivityKind
    {
        None = 0,
        FacilityRecreation = 1,
        PeerChat = 2,
        CaretakerHelp = 3
    }

    public enum WeatherKind
    {
        Sunny = 0,
        Breeze = 1,
        LightRain = 2,
        Starry = 3
    }

    public enum SeasonKind
    {
        Spring = 0,
        Summer = 1,
        Autumn = 2,
        Winter = 3
    }

    public class ColonyMilestoneDef
    {
        public string Id;
        public string Title;
        public string Description;
        public int SoftPopCapBonus;
    }

    [Serializable]
    public class ResourceAmount
    {
        public string resourceId;
        public int amount;

        public ResourceAmount() { }

        public ResourceAmount(string resourceId, int amount)
        {
            this.resourceId = resourceId;
            this.amount = amount;
        }
    }

    [Serializable]
    public class ResourceDef
    {
        public string id;
        public string name;
        public string category;
        public string colorHex;
        public bool edible;
        public int foodValue;
        public int initialAmount;
    }

    [Serializable]
    public class ResourceDefList
    {
        public List<ResourceDef> resources = new List<ResourceDef>();
    }

    [Serializable]
    public class BuildingDef
    {
        public string id;
        public string name;
        public string description;
        public int width;
        public int height;
        public List<ResourceAmount> buildCost = new List<ResourceAmount>();
        public float buildTimeSec;
        public int maxWorkers;
        public string inputResource;
        public int inputAmount;
        public string outputResource;
        public int outputAmount;
        public float processTimeSec;
        public int storageCapacity;
        public int userCapacity;
        public string category;
        public string assetId;
        public bool isUnique;
        public int housingCapacity;
    }

    [Serializable]
    public class BuildingDefList
    {
        public List<BuildingDef> buildings = new List<BuildingDef>();
    }

    [Serializable]
    public class SpeciesDef
    {
        public string id;
        public string name;
        public string role = "Worker";
        public string description;
        public string assetPrefix;
        public float moveSpeed;
        public float workSpeed;
        public int carryCapacity;
        public string prototypePath;
        public bool unlockedByDefault;
        public bool canExpedition;

        public SpeciesRole ParsedRole
        {
            get
            {
                if (string.Equals(role, "Commander", StringComparison.OrdinalIgnoreCase)) return SpeciesRole.Commander;
                if (string.Equals(role, "Traffic", StringComparison.OrdinalIgnoreCase)) return SpeciesRole.Traffic;
                if (string.Equals(role, "Mama", StringComparison.OrdinalIgnoreCase)) return SpeciesRole.Mama;
                return SpeciesRole.Worker;
            }
        }
    }

    [Serializable]
    public class StageDef
    {
        public string id;
        public string name;
        public string cultureTheme;
        public string description;
        public int mapWidth = 64;
        public int mapHeight = 64;
        public int mapSeed = 1001;
        public float progressionPaceScale = 1.0f;
        public string growthProfile = "fast_verify";
        public int outputMultiplier = 1;
        public int carryMultiplier = 1;
        public int constructionCostPercent = 100;
        public int recipeCostPercent = 100;
        public int clearTargetPopulation = 20;
        public float clearTargetSatisfaction = 80.0f;
        public float clearHoldSeconds = 8.0f;
        public float offWaterwaySpeedFactor = 0.40f;
        public float waterwayBaseSpeedFactor = 1.65f;
        public int waterwayCongestionCapacity = 2;
        public int waterwayCostLumber = 1;
    }

    [Serializable]
    public class StageDefList
    {
        public List<StageDef> stages = new List<StageDef>();
    }

    [Serializable]
    public class UpgradeNodeDef
    {
        public string id;
        public string speciesId;
        public int tier;
        public string name;
        public string description;
        public string prerequisiteId;
        public List<ResourceAmount> costs = new List<ResourceAmount>();
        public float moveSpeedBonusPct;
        public float workSpeedBonusPct;
        public int carryCapacityBonus;
        public float staminaDrainReductionPct;
        public float satisfactionBonus;
        public float autoCooldownReductionPct;
        public float congestionResistancePct;
        public float buildSpeedBonusPct;
        public float expeditionTimeReductionPct;
        public int expeditionLoadBonus;
        public int specialtyBonus;
    }

    [Serializable]
    public class UpgradeTreeDefList
    {
        public List<UpgradeNodeDef> upgrades = new List<UpgradeNodeDef>();
    }

    public struct SpeciesUpgradeModifiers
    {
        public float MoveSpeedMultiplier;
        public float WorkSpeedMultiplier;
        public int CarryCapacityBonus;
        public float StaminaDrainMultiplier;
        public float SatisfactionBonus;
        public float AutoCooldownMultiplier;
        public float CongestionResistance;
        public float BuildSpeedBonusPct;
        public float ExpeditionTimeReductionPct;
        public int ExpeditionLoadBonus;
        public int SpecialtyBonus;

        public static SpeciesUpgradeModifiers Identity => new SpeciesUpgradeModifiers
        {
            MoveSpeedMultiplier = 1f,
            WorkSpeedMultiplier = 1f,
            CarryCapacityBonus = 0,
            StaminaDrainMultiplier = 1f,
            SatisfactionBonus = 0f,
            AutoCooldownMultiplier = 1f,
            CongestionResistance = 0f
        };
    }

    [Serializable]
    public class AutomationPolicy
    {
        public bool AllowAutoBuild = true;
        public bool AllowAutoWaterway = true;
        public bool AllowAutoProduce = true;
    }

    [Serializable]
    public class SpeciesDefList
    {
        public List<SpeciesDef> species = new List<SpeciesDef>();
    }

    [Serializable]
    public class FactoryRecipeDef
    {
        public string speciesId;
        public string displayName;
        public float productionTimeSec;
        public List<ResourceAmount> ingredients = new List<ResourceAmount>();
    }

    [Serializable]
    public class FactoryRecipeDefList
    {
        public List<FactoryRecipeDef> recipes = new List<FactoryRecipeDef>();
    }

    public class GameConfigDatabase
    {
        public readonly Dictionary<string, ResourceDef> Resources = new Dictionary<string, ResourceDef>();
        public readonly List<ResourceDef> ResourceOrder = new List<ResourceDef>();

        public readonly Dictionary<string, BuildingDef> Buildings = new Dictionary<string, BuildingDef>();
        public readonly List<BuildingDef> BuildingOrder = new List<BuildingDef>();

        public readonly Dictionary<string, SpeciesDef> Species = new Dictionary<string, SpeciesDef>();
        public readonly List<SpeciesDef> SpeciesOrder = new List<SpeciesDef>();

        public readonly Dictionary<string, FactoryRecipeDef> Recipes = new Dictionary<string, FactoryRecipeDef>();
        public readonly List<FactoryRecipeDef> RecipeOrder = new List<FactoryRecipeDef>();

        public readonly Dictionary<string, StageDef> Stages = new Dictionary<string, StageDef>();
        public readonly List<StageDef> StageOrder = new List<StageDef>();

        public readonly Dictionary<string, UpgradeNodeDef> Upgrades = new Dictionary<string, UpgradeNodeDef>();
        public readonly List<UpgradeNodeDef> UpgradeOrder = new List<UpgradeNodeDef>();

        public static GameConfigDatabase LoadFromResources()
        {
            var resText = UnityEngine.Resources.Load<TextAsset>("Data/resources");
            var bldgText = UnityEngine.Resources.Load<TextAsset>("Data/buildings");
            var spText = UnityEngine.Resources.Load<TextAsset>("Data/species");
            var recText = UnityEngine.Resources.Load<TextAsset>("Data/factory_recipes");
            var stgText = UnityEngine.Resources.Load<TextAsset>("Data/stages");
            var upgText = UnityEngine.Resources.Load<TextAsset>("Data/upgrade_trees");

            return LoadFromJson(
                resText != null ? resText.text : "{}",
                bldgText != null ? bldgText.text : "{}",
                spText != null ? spText.text : "{}",
                recText != null ? recText.text : "{}",
                stgText != null ? stgText.text : "{}",
                upgText != null ? upgText.text : "{}"
            );
        }

        public static GameConfigDatabase LoadFromJson(
            string resourcesJson,
            string buildingsJson,
            string speciesJson,
            string recipesJson,
            string stagesJson = "{}",
            string upgradesJson = "{}")
        {
            var db = new GameConfigDatabase();
            var resList = JsonUtility.FromJson<ResourceDefList>(resourcesJson);
            if (resList?.resources != null)
            {
                foreach (var r in resList.resources)
                {
                    if (!string.IsNullOrEmpty(r.id))
                    {
                        db.Resources[r.id] = r;
                        db.ResourceOrder.Add(r);
                    }
                }
            }

            var bldgList = JsonUtility.FromJson<BuildingDefList>(buildingsJson);
            if (bldgList?.buildings != null)
            {
                foreach (var b in bldgList.buildings)
                {
                    if (!string.IsNullOrEmpty(b.id))
                    {
                        db.Buildings[b.id] = b;
                        db.BuildingOrder.Add(b);
                    }
                }
            }

            var spList = JsonUtility.FromJson<SpeciesDefList>(speciesJson);
            if (spList?.species != null)
            {
                foreach (var s in spList.species)
                {
                    if (!string.IsNullOrEmpty(s.id))
                    {
                        db.Species[s.id] = s;
                        db.SpeciesOrder.Add(s);
                    }
                }
            }

            var recList = JsonUtility.FromJson<FactoryRecipeDefList>(recipesJson);
            if (recList?.recipes != null)
            {
                foreach (var r in recList.recipes)
                {
                    if (!string.IsNullOrEmpty(r.speciesId))
                    {
                        db.Recipes[r.speciesId] = r;
                        db.RecipeOrder.Add(r);
                    }
                }
            }

            if (!string.IsNullOrEmpty(stagesJson))
            {
                var stgList = JsonUtility.FromJson<StageDefList>(stagesJson);
                if (stgList?.stages != null)
                {
                    foreach (var st in stgList.stages)
                    {
                        if (!string.IsNullOrEmpty(st.id))
                        {
                            db.Stages[st.id] = st;
                            db.StageOrder.Add(st);
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(upgradesJson))
            {
                var upgList = JsonUtility.FromJson<UpgradeTreeDefList>(upgradesJson);
                if (upgList?.upgrades != null)
                {
                    foreach (var up in upgList.upgrades)
                    {
                        if (!string.IsNullOrEmpty(up.id))
                        {
                            db.Upgrades[up.id] = up;
                            db.UpgradeOrder.Add(up);
                        }
                    }
                }
            }

            if (db.StageOrder.Count == 0)
            {
                var defStage = new StageDef
                {
                    id = "stage1_koromo_canal",
                    name = "Stage 1: ころも水郷の村",
                    cultureTheme = "木と水路の田園ころも村",
                    description = "最初の箱庭ステージ"
                };
                db.Stages[defStage.id] = defStage;
                db.StageOrder.Add(defStage);
            }

            return db;
        }

        public string GetResourceName(string id)
        {
            if (Resources.TryGetValue(id, out var def)) return def.name;
            if (id == "organic_waste") return "生ごみ";
            if (id == "compost") return "たい肥";
            return id;
        }
    }

    public class SimDebugSettings
    {
        public float WorkSpeedMultiplier = 1.0f;
        public float BuildTimeMultiplier = 1.0f;
        public bool FreezeNeeds = false;
        public bool ShowPaths = false;
        public bool ShowReservations = false;
        public bool ShowAgentStates = false;
    }

    public class ResourceFlowRecord
    {
        public int Gathered;
        public int Processed;
        public int Consumed;
    }
}
