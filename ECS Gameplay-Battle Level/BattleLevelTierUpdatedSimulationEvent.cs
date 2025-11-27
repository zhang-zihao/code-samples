// ************************************************************************
// File Name:   BattleLevelTierUpdatedSimulationEvent.cs
// Purpose:     Simulation event for battle level tier updated
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// ************************************************************************
namespace Zero.SimulationEvents
{
    public struct BattleLevelTierUpdatedSimulationEvent
    {
        public bool IsLocalPlayer;
        public int NetEntityId;
        public int NewTier;
    }
}