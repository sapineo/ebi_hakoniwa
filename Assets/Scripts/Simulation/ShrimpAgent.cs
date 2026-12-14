using System.Collections.Generic;
using UnityEngine;

namespace EbiHakoniwa.Simulation
{
    public class ShrimpAgent
    {
        public int Id;
        public string SpeciesId;
        public string Name;
        public Vector2 GridPos;
        public IsoDirection Facing = IsoDirection.SW;
        public ShrimpMotion Motion = ShrimpMotion.Idle;
        public int HomeBuildingId = -1;
        public JobType AssignedJob = JobType.Auto;
        public ShrimpActivityState ActivityState = ShrimpActivityState.Idle;

        public int TargetBuildingId = -1;
        public Vector2Int TargetTile = new Vector2Int(-1, -1);
        public string PendingResourceId = string.Empty;
        public int PendingAmount;

        public string CarriedResourceId = string.Empty;
        public int CarriedAmount;

        public float Hunger;          // 0 (full) -> 100 (starving)
        public float Fatigue;         // 0 (rested) -> 100 (exhausted)
        public float Stamina = 100f;  // 100 (energetic) -> 0 (exhausted -> immobilized, no death)
        public float Dissatisfaction; // 0 (happy) -> 100 (discontent -> immobilized, no death)
        public float Satisfaction => Mathf.Clamp(100f - Dissatisfaction, 0f, 100f);
        public bool IsImmobilized;
        public float Happiness = 85f;
        public float WorkSkill = 1.0f;
        public WaterwayLayer CurrentLayer = WaterwayLayer.Surface;
        public float RoleActionCooldown;

        public readonly List<Vector2Int> Path = new List<Vector2Int>(64);
        public int PathIndex;
        public float StuckTimer;
        public float ActionTimer;
        public float IdleWaitTimer;
        public float AnimTime;
        public string StatusText = "待機中";

        public bool IsCarrying => !string.IsNullOrEmpty(CarriedResourceId) && CarriedAmount > 0;

        public void ClearTargetAndPath()
        {
            Path.Clear();
            PathIndex = 0;
            TargetBuildingId = -1;
            TargetTile = new Vector2Int(-1, -1);
            PendingResourceId = string.Empty;
            PendingAmount = 0;
            StuckTimer = 0f;
            ActionTimer = 0f;
        }
    }
}
