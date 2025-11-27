using Kodama.GameCore;
using Kodama.GameCore.KodamaECS;
using Plugins.Zero.Rules.Gameplay;
using Zero.Component;
using Zero.Component.Server;
using Zero.Content;
using Zero.Gameplay;
using Zero.Helpers;
using Zero.LiveContent.Settings;
using Zero.Model;
using Zero.Operations;

namespace Plugins.Zero.Rules.Entities
{
    public class PlayerStatSystem : GameSystemRule
    {
        [ContentDependency]
        internal ContentSelectors.GetGameRoomSettings GetGameRoomSettings;
        
        [ContentDependency]
        internal ContentSelectors.GetSkillSettings GetSkillSettings;
        
        [ContentDependency]
        internal ContentSelectors.GetSkillModuleDataSetting GetSkillModuleDataSetting;
        
        [ContentDependency]
        internal ContentSelectors.GetGameCharacterSetting GetGameCharacterSetting;
        [ContentDependency]
        internal ContentSelectors.GetGearSetting GetGearSetting;

        public override void Update(float deltaTime)
        {
            foreach (ComponentsTuple<EntityDiedEventData> tuple in m_Entities.GetAll<EntityDiedEventData>().Include<GameCharacterData>())
            {
                EntityId killer = tuple.C1.Killer;
                EntityHandle killerEntity = m_Entities.GetEntity(killer);
                bool killerIsCharacter = m_Entities.IsValid(killer) && m_Entities.Has<GameCharacterData>(killer);

                GameRoomSettings gameRoomSettings = GameRoomSettingsUtils.GetGameRoomSettings(m_Entities, GetGameRoomSettings);
                if (killer != tuple.Entity.Id && killerIsCharacter)
                {
                    CharacterStatsOperations.AddKillToScore(m_Entities, gameRoomSettings, killer, 1);
                    CombatTrackingOperations.IncrementGenericKill(m_Entities, killer);
                }
                else
                {
                    CharacterStatsOperations.AddKillToScore(m_Entities, gameRoomSettings, tuple.Entity.Id, -1);
                }
                
                CombatTrackingOperations.IncrementKilledWithAlteration(m_Entities, killer, tuple.Entity.Id);
                CombatTrackingOperations.IncrementDeath(m_Entities, tuple.Entity.Id);
                CharacterStatsOperations.IncrementDeathCounter(m_Entities, tuple.Entity.Id);
                
                ApplyPostKillExtrasIfAny(killer);
            }

            // EntityDiedEventData clear in the KillSystem
        }

        private void ApplyPostKillExtrasIfAny(EntityId launcherId)
        {
            string roomSettingName = m_Entities.Context.Get<RoomSettingData>().RoomSettingName;
            GameRoomSettings roomSettings = GetGameRoomSettings(roomSettingName);
            GameModeExtrasSettings extrasSettings = roomSettings.GameModeExtrasSettings;

            EffectSetting effectSetting = extrasSettings.OnHitSkill;
            if(extrasSettings.HasOnHitSkill == false || effectSetting == null || effectSetting.AlterationEffect == null)
                return;
            
            EffectCommonOperations.ForceAddEffect(m_Entities, m_Entities.GetEntity(launcherId), effectSetting);
        }
    }
}