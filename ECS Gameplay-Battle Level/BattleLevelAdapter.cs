// ************************************************************************
// File Name:   BattleLevelAdapter.cs
// Purpose:     Adapter for battle level xp and tier display
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// ************************************************************************

using Bolt.Logging.Core;
using Kodama.GameCore;
using Kodama.GameCore.KodamaECS;
using Zero.Component.EventData;
using Zero.SimulationEvents;

namespace Zero.Rules.Adapters
{
    public sealed class BattleLevelAdapter : AdapterRule
    {
        public override void Update(float deltaTime)
        {
            foreach (ComponentsTuple<BattleLevelXpUpdatedEventData> xpUpdatedData in m_Entities.GetAll<BattleLevelXpUpdatedEventData>())
            {
                EventQueue.Enqueue(new BattleLevelXpUpdatedSimulationEvent()
                {
                    IsLocalPlayer = GameCharacterOperations.IsLocal(m_Entities, xpUpdatedData.C1.NetEntityId),
                    NetEntityId = xpUpdatedData.C1.NetEntityId.GetHashCode(),
                    NewXp = xpUpdatedData.C1.NewXp
                });
                    
            }
            foreach (ComponentsTuple<BattleLevelTierUpdatedEventData> tierUpdatedData in m_Entities.GetAll<BattleLevelTierUpdatedEventData>())
            {
                EventQueue.Enqueue(new BattleLevelTierUpdatedSimulationEvent()
                {
                    IsLocalPlayer = GameCharacterOperations.IsLocal(m_Entities, tierUpdatedData.C1.NetEntityId),
                    NetEntityId = tierUpdatedData.C1.NetEntityId.GetHashCode(),
                    NewTier = tierUpdatedData.C1.NewTier
                });
                    
            }
        }
    }
}