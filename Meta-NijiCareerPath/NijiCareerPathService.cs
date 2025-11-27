// ************************************************************************
// File Name:   NijiCareerPathService.cs
// Purpose:     Service for client Niji Career Path system functionality
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// ************************************************************************

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bolt.Logging.Core;
using Kodama.GameCore;
using Kodama.UI;
using Newtonsoft.Json;
using Plugins.Zero.View;
using UnityEngine;
using Zero.Content;
using Zero.Data;
using Zero.Data.NijiCareerPath;
using Zero.DebugMenu;
using Zero.GameClient.Services;
using Zero.GameClient.Services.ServiceDelegates;
using Zero.GameClient.Tracking;
using Zero.LiveContent.Settings;
using Zero.LiveContent.ViewDescriptors;
using Zero.Rules.Multiplayer;
using Zero.Services.Tracking.DNA;
using Zero.Rules.Tracking;
using Zero.Services.AppUbiServices;
using Zero.Setting;

namespace Zero.Services
{
    [ServiceProvider(typeof(NijiCareerPathService))]
    public class NijiCareerPathService : GameRule
    {
        [ContentDependency] 
        internal ContentSelectors.GetNijiCareerPathSettings GetNijiCareerPathSettings;
        [ContentDependency] 
        internal ContentSelectors.GetNijiCareerPathDivisionSettings GetNijiCareerPathDivisionSettings;
        [ServiceDependency]
        internal CthulhuServices.GetPlayerCareerPathProgress GetPlayerCareerPathProgress;
        [ContentDependency] 
        public ContentSelectors.GetGameRoomSettings GetGameRoomSettings;
        [ContentDependency] 
        public ContentSelectors.GetMapMetaSettings GetMapMetaSettings;
        [ContentDependency] 
        public ViewSelectors.GetMapViewDescriptor GetMapViewDescriptor;
        [ContentDependency]
        public ViewSelectors.GetNijiCareerPathDivisionViewDescriptor GetNijiCareerPathDivisionViewDescriptor;
        
        [ServiceDependency] 
        internal GameRoomService GameRoomService;
        [ServiceDependency]
        internal FlowEventServices.RegisterFlowEvent RegisterFlowEvent;
        [ServiceDependency] 
        internal TrackingServices.SendEvent SendTrackingEvent;
        [ServiceDependency] 
        internal TrackingServices.GetEventInfosStorage GetEventInfosStorage;
        [ServiceDependency]
        internal CthulhuServices.GetCareerPathChallengeStatus GetCareerPathChallengeStatus;
        [ServiceDependency] 
        internal UIService UIService;
        [ServiceDependency] 
        internal LocalPlayerDataService LocalPlayerDataService;
        [ServiceDependency] 
        internal UbiServicesService UbiServicesService;
        [ServiceDependency] 
        internal TimeoutService TimeoutService;
        [ServiceDependency]
        internal CthulhuServices.CreateCareerPathRoom CreateCareerPathRoom;
        
#if ZERO_DEBUG
        [ServiceDependency]
        internal CthulhuServices.Debug_ForceClaimAndUnlockNewChallenge ForceClaimAndUnlockNewChallenge;
        [ServiceDependency]
        internal CthulhuServices.Debug_AddCareerPathCountersCommandAsync AddCareerPathCountersCommand;
#endif
        public event Action<CareerPathUICacheData> OnChallengeSelected;
        public OngoingNijiCareerPathChallengeData OngoingChallengeData;
        
        private  CareerPathUICacheData m_UICacheData = null;
        
        public override void Initialize()
        {
            MarkInitialized();
        }
        
        /// <summary>
        /// Start Challenge
        /// </summary>
        /// <param name="matchmakingRule">matchmaking rule</param>
        public void StartChallengeMatch(MatchmakingRule matchmakingRule)
        {
            string gameRoomSettingsName = GetChallengeSetting(m_UICacheData.LastSelectedDivisionName,
                    m_UICacheData.LastSelectedChallengeIndex).GameRoomSettingName;
            
            TimeoutService.KeepOpened = true;
            CreateCareerPathRoom(m_UICacheData.LastSelectedDivisionName, m_UICacheData.LastSelectedChallengeIndex,
                roomLocation =>
            {
                TimeoutService.KeepOpened = false;
                bool hasJoined = matchmakingRule.JoinMatch(roomLocation, gameRoomSettingsName);
                if (hasJoined)
                {
                    OngoingChallengeData = new OngoingNijiCareerPathChallengeData();
                    OngoingNijiCareerPathChallengeData data = OngoingChallengeData;
                    data.DivisionSettingName = m_UICacheData.LastSelectedDivisionName;
                    data.ChallengeIndex = m_UICacheData.LastSelectedChallengeIndex;
                    data.ProgressBeforeMatch = GetPlayerCareerPathProgress();
                    OngoingChallengeData = data;
                    SendChallengeStartedEvent(m_UICacheData.LastSelectedChallengeIndex, m_UICacheData.LastSelectedDivisionName);    
                } 
            });
        }
        
        /// <summary>
        /// Get updated player progress
        /// </summary>
        /// <param name="divisionSettingName">division setting name</param>
        /// <param name="challengeIndex">challenge index</param>
        /// <returns>player progress</returns>
        public CareerPathChallenge GetChallengeServerData(string divisionSettingName, int challengeIndex)
        {
            PlayerCareerPath careerPathData = GetPlayerCareerPathProgress();
            
            if(careerPathData.Divisions.TryGetValue(divisionSettingName, out CareerPathDivision divisionData))
            {
                if (divisionData.Challenges.Count > challengeIndex)
                {
                    return divisionData.Challenges[challengeIndex];
                }
            }
            
            return null;
        }

        /// <summary>
        /// Get setting name of next challenge to the last unlocked
        /// </summary>
        /// <returns>next challenge setting name, null if there is no next challenge</returns>
        public string GetNextDivisionSettingName()
        {
            PlayerCareerPath careerPathData = GetPlayerCareerPathProgress();
            string nextDivisionSettingName = string.Empty;
            foreach (KeyValuePair<string, CareerPathDivision> pair in careerPathData.Divisions)
            {
                nextDivisionSettingName = pair.Key;
                if (pair.Value.Status != DivisionStatus.Completed && pair.Value.Status != DivisionStatus.Prestige)
                    return pair.Key;
            }

            return nextDivisionSettingName;
        }
        
        /// <summary>
        /// Get highest completed division index 
        /// </summary>
        /// <returns>division index</returns>
        public int GetHighestCompletedDivisionIndex()
        {
            PlayerCareerPath careerPathData = GetPlayerCareerPathProgress();
            int currentDivisionIndex = -1;
            int indexCounter = 0;
            foreach (KeyValuePair<string, CareerPathDivision> pair in careerPathData.Divisions)
            {
                if (pair.Value.Status == DivisionStatus.Completed || pair.Value.Status == DivisionStatus.Prestige)
                    currentDivisionIndex = indexCounter;
                indexCounter++;
            }

            return currentDivisionIndex;
        }
        
        /// <summary>
        /// Get the highest index of a division that player got Prestige
        /// </summary>
        /// <returns>division index</returns>
        public int GetHighestPrestigedDivisionIndex()
        {
            PlayerCareerPath careerPathData = GetPlayerCareerPathProgress();
            int currentDivisionIndex = -1;
            int indexCounter = 0;
            foreach (KeyValuePair<string, CareerPathDivision> pair in careerPathData.Divisions)
            {
                if (pair.Value.Status == DivisionStatus.Prestige)
                    currentDivisionIndex = indexCounter;
                indexCounter++;
            }

            return currentDivisionIndex;
        }

        /// <summary>
        /// Get division status
        /// </summary>
        /// <param name="divisionSettingName">division setting name</param>
        /// <returns></returns>
        public DivisionStatus GetDivisionStatus(string divisionSettingName)
        {
            CareerPathDivision divisionData;
            GetPlayerCareerPathProgress().Divisions.TryGetValue(divisionSettingName, out divisionData);
            if (divisionData != null)
                return divisionData.Status;
            return DivisionStatus.InProgress;
        }
        
        
        /// <summary>
        /// Get division complete requirement
        /// </summary>
        /// <param name="settingName">setting name</param>
        /// <returns>stars required to unlock</returns>
        public int GetDivisionCompleteStarsRequirement(string settingName)
        {
            return GetNijiCareerPathDivisionSettings(settingName).UnlockStarRequirement;
        }

        /// <summary>
        /// Get division prestige requirement
        /// </summary>
        /// <param name="settingName">setting name</param>
        /// <returns>stars required to unlock</returns>
        public int GetDivisionPrestigeStarsRequirement(string settingName)
        {
            int totalStars = 0;
            foreach (NijiCareerPathChallenge challenge in GetNijiCareerPathDivisionSettings(settingName).Challenges)
            {
                totalStars += challenge.Objectives.Count;
            }

            return totalStars;
        }

        /// <summary>
        /// Get division total earned stars
        /// </summary>
        /// <param name="divisionName">division name</param>
        /// <returns>collected stars</returns>
        public int GetDivisionGainedStar(string divisionName)
        {
            CareerPathDivision divisionData; 
            GetPlayerCareerPathProgress().Divisions.TryGetValue(divisionName, out divisionData);
            if (divisionData == null) return 0;
            int totalStars = 0;
            foreach (CareerPathChallenge challenge in divisionData.Challenges)
            {
                foreach (CareerPathObjective objective in challenge.Objectives)
                {
                    if (objective.IsClaimed) totalStars++;
                }
            }

            return totalStars;
        }

        /// <summary>
        /// Is Division Status Updated
        /// </summary>
        /// <param name="status">updated status</param>
        /// <returns>was division status updated</returns>
        public bool IsDivisionStatusUpdated(out DivisionStatus status)
        {
            if (OngoingChallengeData == null)
            {
                status = DivisionStatus.InProgress;
                return false;
            }
            CareerPathDivision divisionProgressPrevious = OngoingChallengeData.ProgressBeforeMatch.Divisions[OngoingChallengeData.DivisionSettingName];
            CareerPathDivision divisionProgressNow =
                GetPlayerCareerPathProgress().Divisions[OngoingChallengeData.DivisionSettingName];
            status = divisionProgressNow.Status;
            return divisionProgressPrevious.Status != divisionProgressNow.Status;
        }

        /// <summary>
        /// Select challenge to join
        /// </summary>
        /// <param name="divisionSettingName">division setting name</param>
        /// <param name="challengeIndex">challenge index</param>
        public void SetSelectionData(string divisionSettingName, int challengeIndex)
        {
            m_UICacheData = new CareerPathUICacheData();
            m_UICacheData.LastSelectedDivisionName = divisionSettingName;
            m_UICacheData.LastSelectedChallengeIndex = challengeIndex;
            OnChallengeSelected?.Invoke(m_UICacheData);
        }

        /// <summary>
        /// Clear challenge selection
        /// </summary>
        public void ClearSelection()
        {
            m_UICacheData = null;
            OnChallengeSelected?.Invoke(m_UICacheData);
        }

        /// <summary>
        /// util method for getting live content setting for specific challenge
        /// </summary>
        /// <param name="divisionIndex">index of division in NijiCareerPathSettings</param>
        /// <param name="challengeIndex">index of challenge in NijiCareerPathDivisionSettings</param>
        /// <returns></returns>
        public NijiCareerPathChallenge GetChallengeSettingAtIndex(int divisionIndex, int challengeIndex)
        {
            NijiCareerPathDivisionSettings divisionSetting = GetDivisionSettingAtIndex(divisionIndex);
            if (divisionSetting == null)
            {
                GlobalLogger.Error(RuleName, "GetChallengeConfig failed as division with index {divisionIndex} is not found. Returning null.", divisionIndex);
                return null;
            }

            List<NijiCareerPathChallenge> challengesSettings = divisionSetting.Challenges;
            if (challengesSettings == null)
            {
                GlobalLogger.Error(RuleName, "GetChallengeConfig failed as division with index {divisionIndex} has no Challenges setup. Returning null.", divisionIndex);
                return null;
            }

            if (challengeIndex >= challengesSettings.Count)
            {
                GlobalLogger.Error(RuleName, "GetChallengeConfig failed as division with index {divisionIndex} has no Challenge setup at index {challengeIndex}. Returning null.", divisionIndex, challengeIndex);
                return null;
            }

            return challengesSettings[challengeIndex];
        }

        /// <summary>
        /// return challenge config
        /// </summary>
        /// <param name="divisionSettingName">division setting name in config</param>
        /// <param name="challengeIndex">index of challenge in the list in division</param>
        /// <returns></returns>
        public NijiCareerPathChallenge GetChallengeSetting(string divisionSettingName, int challengeIndex)
        {
            NijiCareerPathDivisionSettings divisionSettings = GetNijiCareerPathDivisionSettings(divisionSettingName);
            if (divisionSettings == null)
            {
                GlobalLogger.Error(RuleName, 
                    "Division setting with name {divisionSettingName} is not found. Index in NijiCareerPathSettings is {challengeIndex}.", divisionSettingName, challengeIndex);
                return null;
            }

            if (divisionSettings.Challenges.Count <= challengeIndex)
            {
                GlobalLogger.Error(RuleName, 
                    "Division setting with name {divisionSettingName} doesn't have challenge at index {challengeIndex}.", divisionSettingName, challengeIndex);
                return null;
            }

            return divisionSettings.Challenges[challengeIndex];
        }

        /// <summary>
        /// Util method for getting division live content setting
        /// </summary>
        /// <param name="divisionIndex">index of division in NijiCareerPathSettings</param>
        /// <returns></returns>
        private NijiCareerPathDivisionSettings GetDivisionSettingAtIndex(int divisionIndex)
        {
            List<string> divisionNames = GetNijiCareerPathSettings().DivisionsSettingNames;
            if (divisionNames != null && divisionNames.Count > divisionIndex)
            {
                string divisionSettingName = divisionNames[divisionIndex];
                NijiCareerPathDivisionSettings divisionSettings = GetNijiCareerPathDivisionSettings(divisionSettingName);
                if (divisionSettings == null)
                {
                    GlobalLogger.Error(RuleName, "Division setting with name {divisionSettingName} is not found. Index in NijiCareerPathSettings is {divisionIndex}.", divisionSettingName, divisionIndex);
                }

                return divisionSettings;
            }
            else
            {
                GlobalLogger.Error(RuleName, "Division setting name is NOT setup at index {divisionIndex}, but requested. Check NijiCareerPathSettings", divisionIndex);
                return null;
            }
        }

        /// <summary>
        /// get map view descriptor if map existed
        /// </summary>
        /// <param name="mapSettingName">map setting name</param>
        /// <returns></returns>
        public MapViewDescriptor TryGetMapViewDescriptor(string mapSettingName)
        {
            foreach (MapMetaConfig config in GetMapMetaSettings().MapMetas)
            {
                if(string.Equals(config.MapSettingName, mapSettingName))
                {
                    return GetMapViewDescriptor(config.MapMetaViewID);
                };
            }

            return null;
        }

        /// <summary>
        /// get division view descriptor
        /// </summary>
        /// <param name="index">division index</param>
        /// <returns>division view selector</returns>
        public NijiCareerPathDivisionViewDescriptor GetDivisionViewDescriptorAtIndex(int index)
        {
            if (index == -1)
                return GetNijiCareerPathDivisionViewDescriptor(GetNijiCareerPathSettings().BlankDivisionViewID);
            
            if (index >= GetNijiCareerPathSettings().DivisionsSettingNames.Count) return null;
            
            return GetNijiCareerPathDivisionViewDescriptor(
                GetNijiCareerPathDivisionSettings(GetNijiCareerPathSettings().DivisionsSettingNames[index])
                    .DivisionViewID);
        }
        
#if ZERO_DEBUG
        string m_Query = string.Empty;
        private string m_Counter = string.Empty;
        
        [DebugMenu("Career Path", DebugCategory.GamePlay)]
        public void CareerPathCheats(DebugContext ctx)
        {
            ctx.TextField("Query", ref m_Query);
            if (!string.IsNullOrEmpty(m_Query))
            {
                if (GUILayout.Button($"Claim ({m_Query})"))
                {
                    string[] tokens = m_Query.Split(new[] { ' ', ',', '-' }, StringSplitOptions.RemoveEmptyEntries);
                    if (tokens.Length < 3 || int.TryParse(tokens[1], out int challengeIndex) == false || int.TryParse(tokens[2], out int objectiveIndex) == false)
                    {
                        GlobalLogger.Error(RuleName, "Claim command should be in format: <divisionSettingName> <challengeIndex> <objectiveIndex>");
                        return;
                    }
                    ForceClaimAndUnlockNewChallenge(tokens[0], challengeIndex, objectiveIndex, code =>
                    {
                        GlobalLogger.Error(RuleName, "Claim command result: {code}", code);
                    });
                }
                
            }
            
            ctx.TextField("Counter", ref m_Counter);
            
            if (!string.IsNullOrEmpty(m_Counter))
            {
                string[] tokens = m_Counter.Split(',');
                if (tokens.Length < 3 || int.TryParse(tokens[1], out int challengeIndex) == false) return;
                if (GUILayout.Button("Add"))
                {
                    AddCareerPathCountersCommand.Invoke(tokens[0], challengeIndex, tokens[2]);
                }
                if (GUILayout.Button("Run ClaimChallengeRewards"))
                {
                    
                }
            }
            GUILayout.Label("-------------------");
            
            if (GUILayout.Button($"Get Path Progress"))
            {
                PlayerCareerPath careerPathProgress = GetPlayerCareerPathProgress();
                string data = JsonConvert.SerializeObject(careerPathProgress);
                GlobalLogger.Error(RuleName, "Career Path Progress: {data}", data);
            }
        }
        #endif
        
        
        ///  <summary>
        /// Get challenge status
        ///  </summary>
        ///  <param name="callback">callback</param>
        ///  <param name="divisionSettingName">division setting name</param>
        ///  <param name="challengeIndex">challenge index</param>
        public void GetChallengeStatus(string divisionSettingName, int challengeIndex, Action<bool, bool> callback)
        {
            GetCareerPathChallengeStatus.Invoke(divisionSettingName,  challengeIndex, status =>
            {
                bool isMainObjectiveComplete = (status & CareerPathChallengeStatus.PrimaryCompleted) 
                                               == CareerPathChallengeStatus.PrimaryCompleted; 
                bool isExtraObjectiveComplete = (status & CareerPathChallengeStatus.SecondaryCompleted)
                                                == CareerPathChallengeStatus.SecondaryCompleted;
                
                callback?.Invoke(isMainObjectiveComplete, isExtraObjectiveComplete);

                SendChallengeEndedTrackingEvent(challengeIndex, isMainObjectiveComplete, isMainObjectiveComplete,
                    isExtraObjectiveComplete);

                OngoingChallengeData.Status = status;
            });
        }

        /// <summary>
        /// is new division unlocked
        /// </summary>
        /// <returns>was a new division unlocked</returns>
        private bool IsNewDivisionUnlocked(out string divisionSettingName)
        {
            divisionSettingName = string.Empty;
            Dictionary<string, CareerPathDivision> oldDivisions =
                OngoingChallengeData.ProgressBeforeMatch.Divisions;
            PlayerCareerPath newProgress = GetPlayerCareerPathProgress();
            Dictionary<string, CareerPathDivision> updatedDivisions = newProgress.Divisions;
            foreach (KeyValuePair<string, CareerPathDivision> division in updatedDivisions)
            {
                if (oldDivisions.ContainsKey(division.Key) == false)
                {
                    divisionSettingName = division.Key;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Send challenge started analytics event
        /// </summary>
        /// <param name="challengeId">challenge id</param>
        /// <param name="divisionId">division id</param>
        private void SendChallengeStartedEvent(int challengeId, string divisionId)
        {
            List<object> values = GetEventInfosStorage();
            values.Add(DNAEventParams.CAREER_PATH_CHALLENGE_ID);
            values.Add(challengeId.ToString());
            values.Add(DNAEventParams.CAREER_PATH_DIVISION_ID);
            values.Add(GetNijiCareerPathSettings().DivisionsSettingNames.IndexOf(divisionId).ToString());
            
            SendTrackingEvent(TrackingThirdParty.DNA, DNAEventNames.CAREER_PATH_CHALLENGE_STARTED, values);
        }

        /// <summary>
        /// Send challenge tracking event
        /// </summary>
        /// <param name="challengeId">challenge id</param>
        /// <param name="isSuccess">was challenge success</param>
        /// <param name="mainObjectiveCompleted">is primary objective completed</param>
        /// <param name="extraObjectiveCompleted">is secondary objective completed</param>
        private void SendChallengeEndedTrackingEvent(int challengeId, bool isSuccess, bool mainObjectiveCompleted, bool extraObjectiveCompleted)
        {
            LocalSaveMatchData lastPlayedGameData = LocalPlayerDataService.GetData<LocalSaveMatchData>() ?? new LocalSaveMatchData();
            List<object> values = GetEventInfosStorage();
            values.Add(DNAEventParams.CAREER_PATH_CHALLENGE_ID);
            values.Add(challengeId.ToString());
            values.Add(DNAEventParams.CAREER_PATH_CHALLENGE_STATUS);
            values.Add(isSuccess ? CAREER_PATH_CHALLENGE_STATUS.SUCCESS : CAREER_PATH_CHALLENGE_STATUS.FAILED);
            values.Add(DNAEventParams.CAREER_PATH_OBJECTIVES_COMPLETED);
            List<int> completedObjectives = new List<int>();
            if(mainObjectiveCompleted) completedObjectives.Add(0);
            if(extraObjectiveCompleted) completedObjectives.Add(1);
            values.Add(string.Join(',', completedObjectives));
            values.Add(DNAEventParams.CAREER_PATH_MATCH_ID);
            values.Add(lastPlayedGameData.LastPlayedMatchId);
            SendTrackingEvent(TrackingThirdParty.DNA, DNAEventNames.CAREER_PATH_CHALLENGE_ENDED, values);
        }
        
        /// <summary>
        /// Send player rank-up tracking event
        /// </summary>
        /// <param name="newDivisionName"></param>
        public void CheckForRankUpAndSendEvent()
        {            
            
            List<object> values = GetEventInfosStorage();
            values.Add(DNAEventParams.CAREER_PATH_USER_ID);
            values.Add(UbiServicesService.ProfileId);
            values.Add(DNAEventParams.CAREER_PATH_NEW_DIVISION_ID);
            values.Add((GetNijiCareerPathSettings().DivisionsSettingNames.IndexOf(OngoingChallengeData.DivisionSettingName) + 1).ToString());
            SendTrackingEvent(TrackingThirdParty.DNA, DNAEventNames.CAREER_PATH_RANKUP, values);
        }
    }

    /// <summary>
    /// Ongoing callenge data
    /// </summary>
    public class OngoingNijiCareerPathChallengeData
    {
        /// <summary>
        /// division setting name
        /// </summary>
        public string DivisionSettingName;
        /// <summary>
        /// challenge index
        /// </summary>
        public int ChallengeIndex;
        /// <summary>
        /// player progress before match is finished
        /// </summary>
        public PlayerCareerPath ProgressBeforeMatch;
        /// <summary>
        /// challenge status
        /// </summary>
        public CareerPathChallengeStatus Status;
    }
    
    /// <summary>
    /// Selected challenge data
    /// </summary>
    public class CareerPathUICacheData
    {
        /// <summary>
        /// division setting name
        /// </summary>
        public string LastSelectedDivisionName;
        /// <summary>
        /// challenge index
        /// </summary>
        public int LastSelectedChallengeIndex;
    }
}