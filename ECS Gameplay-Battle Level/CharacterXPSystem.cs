// *************************************************************************************
// File Name:   CharacterXPSystem.cs
// Purpose:     Handle xp and tier for battle level during gameplay
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// *************************************************************************************
using Kodama.GameCore;
using Kodama.GameCore.KodamaECS;
using Plugins.Zero.Rules.Net;
using Zero.Component;
using Zero.Component.Server;
using Zero.Content;
using Zero.LiveContent.Settings;
using Zero.Model;
using Zero.Model.NetEvents;
using Zero.Net.NetEventSerialization;
using Zero.Operations;

namespace Plugins.Zero.Rules.Entities
{
    public class CharacterXPSystem : GameSystemRule
    {
        [ContentDependency]
        internal ContentSelectors.GetGameRoomSettings GetGameRoomSettings;
        public override void Update(float deltaTime)
        {
            //every time there's a kill
            foreach (ComponentsTuple<EntityDiedEventData> tuple in m_Entities.GetAll<EntityDiedEventData>().Include<GameCharacterData>())
            {
                string roomSettingName = m_Entities.Context.Get<RoomSettingData>().RoomSettingName;
                GameModeSpecificSettings gameModeSpecificSettings = GetGameRoomSettings(roomSettingName).GameModeSpecificSettings;
                if (!gameModeSpecificSettings.HasBattleLevel) 
                    return;
                
                HandleKillerXpChange(tuple, gameModeSpecificSettings);

                HandleKilledCharacterXpChange(tuple, gameModeSpecificSettings);
            }
        }

        /// <summary>
        /// check and modify xp and tier and send out event
        /// </summary>
        /// <param name="tuple">entity data of the kill</param>
        /// <param name="gameModeSpecificSettings">GameRoomSettings->GameModeSpecificSettings</param>
        private void HandleKillerXpChange(ComponentsTuple<EntityDiedEventData> tuple, GameModeSpecificSettings gameModeSpecificSettings)
        {
            //give killer increment of xp
            EntityId killer = tuple.C1.Killer;

            BattleLevelTier oldTier = CharacterStatsOperations.GetCurrentBattleLevelTier(m_Entities, killer, gameModeSpecificSettings);
            
            int newXp = CharacterStatsOperations.IncrementBattleLevelXp(m_Entities, killer, gameModeSpecificSettings, BattleLevelXpSource.Kill);
                
            EntityHandle killerEntity = m_Entities.GetEntity(killer);
            uint netEntityId = m_Entities.Get<NetEntityData>(killer).NetEntityId;
            BattleLevelXpUpdatedNetEventData battleLevelXpUpdatedNetEventData =
                new BattleLevelXpUpdatedNetEventData()
                {
                    NetEntityId = netEntityId,
                    NewXp = newXp
                };
                    
            NetEventOperations.SendNetEventToInterestedActors(
                m_Entities,
                killerEntity,
                ZeroNetEvent.BattleLevelXpUpdated,
                BattleLevelXpUpdatedNetEventOperations.SerializeNetEventData(in battleLevelXpUpdatedNetEventData));
                
            BattleLevelTier newTier = CharacterStatsOperations.GetCurrentBattleLevelTier(newXp, gameModeSpecificSettings);
            if (newTier.Level != oldTier.Level)
            {
                BattleLevelTierUpdatedNetEventData battleLevelTierUpdatedNetEventData =
                    new BattleLevelTierUpdatedNetEventData()
                    {
                        NetEntityId = netEntityId,
                        NewTier = newTier.Level
                    };
                NetEventOperations.SendNetEventToInterestedActors(
                    m_Entities,
                    killerEntity,
                    ZeroNetEvent.BattleLevelTierUpdated,
                    BattleLevelTierUpdatedNetEventOperations.SerializeNetEventData(in battleLevelTierUpdatedNetEventData));
            }
        }

        /// <summary>
        /// Deduct tier's xp for the killed entity
        /// </summary>
        /// <param name="tuple">entity data of the kill</param>
        /// <param name="gameModeSpecificSettings">GameRoomSettings->GameModeSpecificSettings</param>
        private void HandleKilledCharacterXpChange(ComponentsTuple<EntityDiedEventData> tuple, GameModeSpecificSettings gameModeSpecificSettings)
        {
            //deduct xp penalty from the killed
            EntityHandle killed = tuple.Entity;
            uint netEntityId = m_Entities.Get<NetEntityData>(killed.Id).NetEntityId;
            
            BattleLevelTier oldTier = CharacterStatsOperations.GetCurrentBattleLevelTier(m_Entities, killed.Id, gameModeSpecificSettings);
            
            int newXp = CharacterStatsOperations.DeductBattleLevelXpOnDeath(m_Entities, killed, gameModeSpecificSettings);
            
            BattleLevelXpUpdatedNetEventData battleLevelXpUpdatedNetEventData =
                new BattleLevelXpUpdatedNetEventData()
                {
                    NetEntityId = netEntityId,
                    NewXp = newXp
                };
                    
            NetEventOperations.SendNetEventToInterestedActors(
                m_Entities,
                killed,
                ZeroNetEvent.BattleLevelXpUpdated,
                BattleLevelXpUpdatedNetEventOperations.SerializeNetEventData(in battleLevelXpUpdatedNetEventData));
                
            BattleLevelTier newTier = CharacterStatsOperations.GetCurrentBattleLevelTier(newXp, gameModeSpecificSettings);
            if (newTier.Level != oldTier.Level)
            {
                BattleLevelTierUpdatedNetEventData battleLevelTierUpdatedNetEventData =
                    new BattleLevelTierUpdatedNetEventData()
                    {
                        NetEntityId = netEntityId,
                        NewTier = newTier.Level
                    };
                NetEventOperations.SendNetEventToInterestedActors(
                    m_Entities,
                    killed,
                    ZeroNetEvent.BattleLevelTierUpdated,
                    BattleLevelTierUpdatedNetEventOperations.SerializeNetEventData(in battleLevelTierUpdatedNetEventData));
            }
        }
    }
}