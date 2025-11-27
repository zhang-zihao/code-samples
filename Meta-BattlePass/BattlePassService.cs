// ************************************************************************
// File Name:   BattlePassService.cs
// Purpose:     Service for client Battle Pass system functionality
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2024 Ubisoft Abu Dhabi
// ************************************************************************
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bolt.Logging.Core;
using CthulhuTools.Tool.Date;
using Kodama.GameCore;
using Kodama.Injection;
using Plugins.Zero.View;
using Zero.Content;
using Zero.Data;
using Zero.GameClient.Services.ServiceDelegates;
using Zero.GameClient.Tracking;
using Zero.LiveContent.Settings;
using Zero.Model;
using Zero.Model.Matchmaking;
using Zero.Services.Tracking.DNA;
using Zero.UI;

namespace Zero.Services
{
    [ServiceProvider(typeof(BattlePassService))]
    public class BattlePassService: GameRule
    {
        private const string CURRENT_TIMER_KEY = "current_battle_pass";
        private const string FUTURE_TIMER_KEY = "future_battle_pass";
        
        [ServiceDependency]
        internal TimerService TimerService;
        [ServiceDependency]
        internal TimeoutService TimeoutService;
        [ServiceDependency]
        internal LimitedTimeExperienceService LimitedTimeExperienceService;
        [ServiceDependency]
        internal FlowEventServices.RegisterFlowEvent RegisterFlowEvent;
        [ServiceDependency]
        internal FlowEventServices.UnregisterFlowEvent UnregisterFlowEvent;
        [ServiceDependency]
        internal UniversalTimeServices.GetUTCDateTime GetUTCDateTime;
        [ServiceDependency]
        internal CthulhuServices.ClaimBattlePassRewardAsync ClaimBattlePassRewardAsync; 
        [ServiceDependency]
        internal CthulhuServices.ClaimUnlockedRewardsAsync ClaimUnlockedRewardsAsync; 
        [ServiceDependency]
        internal CthulhuServices.GetPlayerBattlePassProgress GetPlayerBattlePassProgress;
        [ServiceDependency]
        internal CthulhuServices.PurchasePremiumBattlePassAsync PurchasePremiumBattlePassAsync;
        [ServiceDependency]
        internal CthulhuServices.RefreshBattlePassAsync RefreshBattlePassAsync; 
        [ServiceDependency] 
        internal TrackingServices.SendEvent SendTrackingEvent;
        [ServiceDependency]
        internal TrackingServices.SendPlayerProgressionEvent SendPlayerProgressionEvent;
        [ServiceDependency] 
        internal TrackingServices.GetEventInfosStorage GetEventInfosStorage;
        [ContentDependency] 
        internal ContentSelectors.GetBattlePassScheduleSettings GetBattlePassScheduleSettings;
        [ContentDependency] 
        internal ContentSelectors.GetBattlePassTemplateSettings GetBattlePassTemplateSettings;
        [ContentDependency] 
        internal ContentSelectors.GetCurrencySettings GetCurrencySettings;
        [ServiceDependency]
        internal CthulhuServices.GetCurrencies GetCurrencies;
        [ContentDependency] 
        internal ContentSelectors.GetBloodStainSetting GetBloodStainSetting;
        [ContentDependency] 
        internal ContentSelectors.GetEmoteSetting GetEmoteSetting;
        [ContentDependency] 
        internal ContentSelectors.GetProfilePictureSetting GetProfilePictureSetting;
        [ContentDependency] 
        internal ContentSelectors.GetRailgunSetting GetRailgunSetting;
        [ContentDependency] 
        internal ContentSelectors.GetVictoryAnimSetting GetVictoryAnimSetting;
        [ContentDependency]
        internal ContentSelectors.GetAllCurrencySettingsNames GetAllCurrencySettingsNames;
        [ContentDependency]
        internal ViewSelectors.GetBattlePassViewDescriptor GetBattlePassViewDescriptor;
        [InjectDependencies]
        public UIContentSchedulingContext m_ContentSchedulingContext = new UIContentSchedulingContext();

        public BattlePassTemplatesSettings CurrentBattlePassTemplatesSettings;
        public BattlePassScheduleData CurrentBattlePassScheduleData;
        public Action OnBattlePassSeasonStarted;
        public Action OnBattlePassSeasonTimerEnd;
        public Action OnPremiumPassPurchased;

        private Timer m_FutureBattlePassTimer;
        private Timer m_CurrentBattlePassTimer;
        
        public override void Initialize()
        {
            RegisterFlowEvent(ZeroFlowEvent.ContentUpdated, OnContentUpdated);
            OnBattlePassSeasonTimerEnd += OnBattlePassEnded;
            MarkInitialized();
        }

        public override void Unload()
        {
            UnregisterFlowEvent(ZeroFlowEvent.ContentUpdated, OnContentUpdated);
            OnBattlePassSeasonTimerEnd -= OnBattlePassEnded;
            base.Unload();
        }

        /// <summary>
        /// call server to grant past battle pass rewards, and create new progress for next version
        /// </summary>
        private void OnBattlePassEnded()
        {
            RefreshBattlePassAsync((result) =>
            {
                if(result)
                    GlobalLogger.Info(RuleName, "Rewards from previous battle pass sent to mailbox");
            });
        }

        /// <summary>
        /// Refresh battle pass schedule if there's a live content patch, or at login
        /// </summary>
        /// <param name="ev"></param>
        /// <param name="payload"></param>
        private void OnContentUpdated(ZeroFlowEvent ev, object payload)
        {
            CheckBattlePassSchedule();
        }

        /// <summary>
        /// Cache the current active schedule, and update timers
        /// </summary>
        private void CheckBattlePassSchedule()
        {
            CurrentBattlePassScheduleData = null;
            
            //get schedule and init timer FROM CONFIG
            CurrentBattlePassScheduleData = GetActiveBattlePassSchedule();
            if (CurrentBattlePassScheduleData == null)
            {
                GlobalLogger.Info(RuleName,"No battle pass is active, according to live content schedule");
                CurrentBattlePassTemplatesSettings = null;

                //add a timer for incoming battle pass
                BattlePassScheduleData nearestFutureSchedule = GetNextUpBattlePassSchedule();
                if (nearestFutureSchedule != null)
                {
                    SetFutureBattlePassTimer(nearestFutureSchedule);
                }
                //disable battle pass entrance
                return;
            }
            
            //found active battle pass settings
            GlobalLogger.Info(RuleName,"Found active battle pass schedule {CurrentBattlePassScheduleData.BattlePassVersion}", CurrentBattlePassScheduleData.BattlePassVersion);
            CurrentBattlePassTemplatesSettings = GetBattlePassTemplateSettings(CurrentBattlePassScheduleData.TemplateId);
            ReInitTimer();
            OnBattlePassSeasonStarted?.Invoke();
        }

        /// <summary>
        /// Set the timer for the battle pass, clear any old timer
        /// Runs whenever:
        /// 1.player login
        /// or 2.live content updated
        /// or 3.old battle pass ended or new battle pass started within the session
        /// </summary>
        private void ReInitTimer()
        {
            if (CurrentBattlePassScheduleData == null) return;
            
            if (m_CurrentBattlePassTimer != null)
            {
                TimerService.UnregisterTimer(CURRENT_TIMER_KEY);
            }
            
            float timeLeftForBattlePass = GetBattlePassTimeLeftInSeconds(CurrentBattlePassScheduleData);
            m_CurrentBattlePassTimer = TimerService.RegisterTimerWithDuration(CURRENT_TIMER_KEY, timeLeftForBattlePass);
            m_CurrentBattlePassTimer.OnComplete += OnTimerComplete;
        }
        
        /// <summary>
        /// set the timer for upcoming battle pass, if there is no battle pass currently active
        /// </summary>
        /// <param name="nearestFutureSchedule">The schedule data of upcoming battle pass</param>
        private void SetFutureBattlePassTimer(BattlePassScheduleData nearestFutureSchedule)
        {
            DateTime currentServerTime = GetUTCDateTime();
            DateTime.TryParseExact(nearestFutureSchedule.StartTime, "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime startTimeFromConfig);

            if (m_FutureBattlePassTimer != null)
            {
                TimerService.UnregisterTimer(FUTURE_TIMER_KEY);
            }

            int secondsTillStart = (int)(startTimeFromConfig - currentServerTime).TotalSeconds;
            m_FutureBattlePassTimer = TimerService.RegisterTimerWithDuration(FUTURE_TIMER_KEY, secondsTillStart);
            m_FutureBattlePassTimer.OnComplete += OnTimerComplete;
        }

        private void OnTimerComplete(string timer)
        {
            if (timer == CURRENT_TIMER_KEY)
            {
                OnBattlePassSeasonTimerEnd?.Invoke();
            }
            WaitAndCheckNextBattlePass();
        }

        /// <summary>
        /// when timer reaches, trigger update active battle pass schedule and everything
        /// </summary>
        private async void WaitAndCheckNextBattlePass()
        {
            //add delay to prevent two battle-passes from overlapping
            await Task.Delay(1000);
            CheckBattlePassSchedule();
        }

        /// <summary>
        /// get end time for current battle pass for UI display usage
        /// </summary>
        /// <returns>date time of end time</returns>
        public DateTime GetBattlePassEndTime()
        {
            DateTime.TryParseExact(CurrentBattlePassScheduleData.StartTime, "dd/MM/yyyy HH:mm:ss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime startTimeFromConfig);
            return startTimeFromConfig.AddSeconds(CurrentBattlePassScheduleData.TimeSpan);
        }

        public Timer GetCurrentBattlePassTimer()
        {
            return m_CurrentBattlePassTimer;
        }

        /// <summary>
        /// get from live content config current live schedule
        /// </summary>
        /// <returns>schedule config data</returns>
        private BattlePassScheduleData GetActiveBattlePassSchedule()
        {
            DateTime currentServerTime = GetUTCDateTime();
            foreach (BattlePassScheduleData configSchedule in GetBattlePassScheduleSettings().Schedule)
            {
                if (String.IsNullOrEmpty(configSchedule.StartTime))
                {
                    GlobalLogger.Error("BattlePass", "DateTime not setup correctly in live content config: start time is blank.");
                    continue;
                }
                if (!DateTime.TryParseExact(configSchedule.StartTime, "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out DateTime startTimeFromConfig))
                {
                    GlobalLogger.Error("BattlePass", "DateTime not setup correctly in live content config: cannot be parsed to dd/MM/yyyy HH:mm:ss. Make sure it's in correct format");
                    continue;
                }

                if (configSchedule.TimeSpan <= 0)
                {
                    GlobalLogger.Error("BattlePass", "Schedule config with battlepass version {configSchedule.BattlePassVersion}: time span is set <=0, please check live content config", configSchedule.BattlePassVersion);
                    continue;
                }

                //if server time is in between start time and end time of THIS battle pass
                if (currentServerTime > startTimeFromConfig)
                {
                    if (currentServerTime < startTimeFromConfig.AddSeconds(configSchedule.TimeSpan))
                    {
                        return configSchedule;
                    }
                }
            }

            return null;
        }
        
        /// <summary>
        /// get upcoming nearest battle pass schedule
        /// </summary>
        /// <returns>nearest battle pass schedule</returns>
        private BattlePassScheduleData GetNextUpBattlePassSchedule()
        {
            DateTime currentServerTime = GetUTCDateTime();
            BattlePassScheduleData nearestFutureSchedule = null;
            foreach (BattlePassScheduleData configSchedule in GetBattlePassScheduleSettings().Schedule)
            {
                if (String.IsNullOrEmpty(configSchedule.StartTime))
                {
                    GlobalLogger.Error("BattlePass", "DateTime not setup correctly in live content config: start time is blank.");
                    continue;
                }
                
                if (!DateTime.TryParseExact(configSchedule.StartTime, "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out DateTime startTimeFromConfig))
                {
                    GlobalLogger.Error("BattlePass", "DateTime not setup correctly in live content config: cannot be parsed to dd/MM/yyyy HH:mm:ss. Make sure it's in correct format");
                    continue;
                }

                if (configSchedule.TimeSpan <= 0)
                {
                    GlobalLogger.Error("BattlePass", "Schedule config: time span is set <=0, please check live content config");
                    continue;
                }
                
                //if server time is in between start time and end time of THIS battle pass
                if (currentServerTime < startTimeFromConfig)
                {
                    if (nearestFutureSchedule == null)
                    {
                        nearestFutureSchedule = configSchedule;
                    }
                    else
                    {
                        DateTime.TryParseExact(configSchedule.StartTime, "dd/MM/yyyy HH:mm:ss",
                            CultureInfo.InvariantCulture,
                            DateTimeStyles.None, out DateTime nearestFutureScheduleStartTimeFromConfig);
                        if (startTimeFromConfig < nearestFutureScheduleStartTimeFromConfig)
                        {
                            nearestFutureSchedule = configSchedule;
                        }
                    }
                }
            }

            return nearestFutureSchedule;
        }

        /// <summary>
        /// get remaining time of active battle pass in seconds
        /// </summary>
        /// <param name="scheduleData"></param>
        /// <returns>float seconds of remaining time</returns>
        private float GetBattlePassTimeLeftInSeconds(BattlePassScheduleData scheduleData)
        {
            DateTime currentServerTime = GetUTCDateTime();
            DateTime.TryParseExact(scheduleData.StartTime, "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime startTimeFromConfig);
            DateTime endTime = startTimeFromConfig.AddSeconds(scheduleData.TimeSpan);
            TimeSpan timeLeft = endTime - currentServerTime;
            return (float)timeLeft.TotalSeconds;
        }

        /// <summary>
        /// check in player battle pass progress if certain reward is claimed
        /// </summary>
        /// <param name="tierIndex">milestone index, starts from 0</param>
        /// <param name="isPremium">bool: is free or premium reward</param>
        /// <returns>true: claimed, false: not yet claimed</returns>
        public bool IsRewardClaimed(int tierIndex, bool isPremium)
        {
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            if (progress.Milestones.ContainsKey(tierIndex.ToString()))
            {
                int claimState = (int)progress.Milestones[tierIndex.ToString()];
                GlobalLogger.Info("battlepass",progress.Milestones[tierIndex.ToString()].ToString());
                if (!isPremium)
                {
                    if (claimState == 1 || claimState == 3)
                    {
                        return true;
                    }
                }
                else
                {
                    if (claimState == 2 || claimState == 3)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
        
        /// <summary>
        /// check in player battle pass progress if we have any reward to claim
        /// </summary>
        /// <returns>true: if reward is there to claim, false: nothing to claim</returns>
        public bool HasAnyRewardToClaim()
        {
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            if (progress.Milestones != null)
            {
                BattlePassTemplatesSettings battlePassTemplatesSettings = GetBattlePassTemplateSettings(CurrentBattlePassScheduleData.TemplateId);
                List<BattlePassMilestone> unlockedMilestones = battlePassTemplatesSettings.Milestones
                    .Where(x => progress.XpEarned >= x.BattleXpRequirement).ToList();
                bool isHackEventOngoing = IsDedSecHackOngoing();
                for (int milestoneIndex = 0; milestoneIndex < unlockedMilestones.Count; milestoneIndex++)
                {
                    BattlePassMilestone thisMilestone = unlockedMilestones[milestoneIndex];
                    if (progress.Milestones.TryGetValue(milestoneIndex.ToString(), out RewardClaimStatus claimState))
                    {
                        if (IsRewardClaimableInConfig(thisMilestone, false, isHackEventOngoing))
                        {
                            if (claimState != RewardClaimStatus.Free && claimState != (RewardClaimStatus.Free| RewardClaimStatus.Premium)) 
                                return true;
                        }

                        if (progress.PremiumPassPurchased &&
                            IsRewardClaimableInConfig(thisMilestone, true, isHackEventOngoing))
                        {
                            if (claimState != RewardClaimStatus.Premium && claimState != (RewardClaimStatus.Free| RewardClaimStatus.Premium)) 
                                return true;
                        }
                    }
                    else
                    {
                        if (progress.PremiumPassPurchased)
                        {
                            if (IsRewardClaimableInConfig(thisMilestone, true, isHackEventOngoing) ||
                                IsRewardClaimableInConfig(thisMilestone, false, isHackEventOngoing))
                            {
                                return true;
                            }
                        }
                        else
                        {
                            if (IsRewardClaimableInConfig(thisMilestone, false, isHackEventOngoing))
                            {
                                return true;
                            }
                        }
                    }
                }
               
            }

            return false;
        }

        /// <summary>
        /// by config only is this a claimable reward
        /// </summary>
        /// <param name="milestone">milestone config</param>
        /// <param name="isPremium">false - free reward, true - premium reward</param>
        /// <param name="isHackEventOngoing">is hack event in effect in BattlepassScheduleSettings config</param>
        /// <returns></returns>
        private bool IsRewardClaimableInConfig(BattlePassMilestone milestone, bool isPremium, bool isHackEventOngoing)
        {
            if (!isPremium)
            {
                if (milestone.FreeReward.RewardSettingName != null && !(milestone.IsFreeRewardHacked && isHackEventOngoing))
                {
                    return true;
                }
            }
            else
            {
                if (milestone.PremiumReward.RewardSettingName != null && !(milestone.IsPremiumRewardHacked && isHackEventOngoing))
                {
                    return true;
                }
            }

            return false;
        }
        
        /// <summary>
        /// check in player battle pass progress count of reward to claim
        /// </summary>
        /// <returns>count of reward to claim</returns>
        public int GetUnclaimedRewardsCount()
        {
            int rewardToClaimCount = 0;
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            if (progress?.Milestones != null && CurrentBattlePassScheduleData != null)
            {
                BattlePassTemplatesSettings battlePassTemplatesSettings = GetBattlePassTemplateSettings(CurrentBattlePassScheduleData.TemplateId);
                List<BattlePassMilestone> unlockedMilestones = battlePassTemplatesSettings.Milestones
                    .Where(x => progress.XpEarned >= x.BattleXpRequirement).ToList();
                for (int milestoneIndex = 0; milestoneIndex < unlockedMilestones.Count; milestoneIndex++)
                {
                    
                    if (progress.Milestones.TryGetValue(milestoneIndex.ToString(), out RewardClaimStatus claimState))
                    {
                        if (unlockedMilestones[milestoneIndex].FreeReward.RewardSettingName != null)
                        {
                            if (claimState != RewardClaimStatus.Free && claimState != (RewardClaimStatus.Free| RewardClaimStatus.Premium))
                                rewardToClaimCount++;
                        }
                        if (progress.PremiumPassPurchased && unlockedMilestones[milestoneIndex].PremiumReward.RewardSettingName != null)
                        {
                            if (claimState != RewardClaimStatus.Premium && claimState != (RewardClaimStatus.Free| RewardClaimStatus.Premium))
                                rewardToClaimCount++;
                        }
                    }
                    else
                    {
                        if (progress.PremiumPassPurchased)
                        {
                            if (unlockedMilestones[milestoneIndex].PremiumReward.RewardSettingName != null || 
                                unlockedMilestones[milestoneIndex].FreeReward.RewardSettingName != null)
                                rewardToClaimCount++;
                        }
                        else
                        {
                            if (unlockedMilestones[milestoneIndex].FreeReward.RewardSettingName != null)
                                rewardToClaimCount++;
                        }
                    }
                }
               
            }

            return rewardToClaimCount;
        }
        
        /// <summary>
        /// if milestone is unlocked
        /// </summary>
        /// <param name="tierIndex">milestone index in config, start from 0</param>
        /// <returns>true: unlocked, false: locked</returns>
        public bool IsTierUnlocked(int tierIndex)
        {
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            if (tierIndex >= CurrentBattlePassTemplatesSettings.Milestones.Count)
            {
                GlobalLogger.Error(RuleName,"IsTierUnlocked: tier index exceeds the config, check live content for battle pass: {CurrentBattlePassTemplatesSettings.ID}", CurrentBattlePassTemplatesSettings.ID);
            }

            BattlePassMilestone tierConfig = CurrentBattlePassTemplatesSettings.Milestones[tierIndex];
            if (progress.XpEarned >= tierConfig.BattleXpRequirement)
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// get max unlocked milestone's index
        /// </summary>
        /// <returns>starts from 0, return -1 if no tier unlocked</returns>
        public int GetMaxUnlockedTierIndex()
        {
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            int tierIndex = -1;
            foreach (BattlePassMilestone milestone in CurrentBattlePassTemplatesSettings.Milestones)
            {
                if (progress.XpEarned < milestone.BattleXpRequirement)
                {
                    return tierIndex;
                }
                tierIndex++;
            }

            return Math.Max(tierIndex,CurrentBattlePassTemplatesSettings.Milestones.Count-1);
        }
        
        /// <summary>
        /// get max unhacked milestone's index
        /// </summary>
        /// <returns>starts from 0, return -1 if no tier unlocked</returns>
        public int GetMaxUnhackedTierIndex()
        {
            int tierIndex = -1;
            foreach (BattlePassMilestone milestone in CurrentBattlePassTemplatesSettings.Milestones)
            {
                if (!milestone.IsFreeRewardHacked && !milestone.IsPremiumRewardHacked)
                {
                    tierIndex++;
                }
                else return tierIndex;
            }

            return Math.Max(tierIndex,CurrentBattlePassTemplatesSettings.Milestones.Count-1);
        }
        
        /// <summary>
        /// get max unlocked milestone's index
        /// </summary>
        /// <returns>starts from 0, return -1 if no tier unlocked</returns>
        private int GetMaxUnlockedTierIndexForTotalXp(int currentBattleXp)
        {
            int tierIndex = -1;
            int totalXp = GetPlayerBattlePassProgress().XpEarned;
            
            foreach (BattlePassMilestone milestone in CurrentBattlePassTemplatesSettings.Milestones)
            {
                if (totalXp + currentBattleXp < milestone.BattleXpRequirement)
                {
                    return tierIndex;
                }
                tierIndex++;
            }

            return Math.Max(tierIndex,CurrentBattlePassTemplatesSettings.Milestones.Count-1);
        }

        /// <summary>
        /// get current xp gained toward next yet-unlocked milestone(next milestone to unlock)
        /// </summary>
        /// <returns>starts from 0, the index of milestone in config</returns>
        public int GetCurrentTierXP()
        {
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            int currentTierIndex = GetMaxUnlockedTierIndex();
            if (currentTierIndex < 0)//if no tier unlocked, this will happen if even first tier in config requires >0 xp
            {
                return progress.XpEarned;
            }
            return progress.XpEarned -
                   (int)CurrentBattlePassTemplatesSettings.Milestones[currentTierIndex].BattleXpRequirement;
        }
        
        /// <summary>
        /// Calls command to purchase premium pass
        /// </summary>
        public void PurchasePremiumPass()
        {
            TimeoutService.KeepOpened = true;
            GlobalLogger.Info(RuleName, "PurchasePremiumPass calling PurchasePremiumBattlePassAsync command");
            PurchasePremiumBattlePassAsync(CurrentBattlePassScheduleData.BattlePassVersion, response =>
            {
                if (response)
                {
                    GlobalLogger.Info(RuleName, "Premium pass for battle pass {CurrentBattlePassScheduleData.BattlePassVersion} successfully purchased", CurrentBattlePassScheduleData.BattlePassVersion);
                    OnPremiumPassPurchased.Invoke();
                    
                    SendTrackingEvent_BattlePassPurchased();
                }
                else
                {
                    GlobalLogger.Error(RuleName, "Premium pass for battle pass {CurrentBattlePassScheduleData.BattlePassVersion} could not be purchased", CurrentBattlePassScheduleData.BattlePassVersion);
                }
                TimeoutService.KeepOpened = false;
            });
        }

        public void SendTrackingEvent_EarnedXP(MatchmakingGameMode matchType, GameEndedPlayerData gameEndedPlayerData, int matchTotalXp)
        {
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            int maxUnlockedMilestoneIndex;
            int previousTierIndex = GetMaxUnlockedTierIndex();
            int newlyAchievedMaxTierIndex = GetMaxUnlockedTierIndexForTotalXp(matchTotalXp);
            
            //reference: https://confluence.ubisoft.com/pages/viewpage.action?pageId=2607108185
            string unlockedRewardString = "";
            if (newlyAchievedMaxTierIndex > previousTierIndex)
            {
                if (newlyAchievedMaxTierIndex >= CurrentBattlePassTemplatesSettings.Milestones.Count)
                {
                    GlobalLogger.Error(RuleName, "SendTrackingEvent_EarnedXP has newlyAchievedMaxTierIndex exceed config Milestones count, not sending this DNA event.");
                    return;
                }
                
                //compile unlocked rewards, for each NEWLY unlocked tier
                StringBuilder stringBuilder = new StringBuilder();
                for (int i = 0; i < newlyAchievedMaxTierIndex - previousTierIndex; i++)
                {
                    int newTierIndex = previousTierIndex + i + 1;
                    
                    BattlePassReward unlockedRewardFree = CurrentBattlePassTemplatesSettings.Milestones[newTierIndex].FreeReward;
                    BattlePassReward unlockedRewardPremium = CurrentBattlePassTemplatesSettings.Milestones[newTierIndex].PremiumReward;
                    bool hasFreeReward = unlockedRewardFree != null && !string.IsNullOrEmpty(unlockedRewardFree.RewardSettingName);
                    bool hasPremiumReward = unlockedRewardPremium != null && !string.IsNullOrEmpty(unlockedRewardPremium.RewardSettingName);
                    
                    if (stringBuilder.Length > 0 && (hasFreeReward || hasPremiumReward)) //if not first iteration, add ',' to separate from last tier's reward
                    {
                        stringBuilder.Append(','); //',' to separate pairs on reward
                    }
                    
                    if (hasFreeReward)
                    {
                        stringBuilder.Append(unlockedRewardFree.RewardSettingName);
                        stringBuilder.Append(':'); //keeping only ':' to keep key/value structure, as we cannot send json string in attribute value currently
                        stringBuilder.Append(unlockedRewardFree.Count);
                        if (hasPremiumReward)
                            stringBuilder.Append(','); //',' to separate pairs on reward
                    }

                    if (hasPremiumReward)
                    {
                        stringBuilder.Append(unlockedRewardPremium.RewardSettingName);
                        stringBuilder.Append(':'); //keeping only ':' to keep key/value structure, as we cannot send json string in attribute value currently
                        stringBuilder.Append(unlockedRewardPremium.Count);
                    }
                }
                
                unlockedRewardString = stringBuilder.ToString();
            }

            int totalBPXp = matchTotalXp + progress.XpEarned;
            
            if(gameEndedPlayerData.MatchRankXp!=0) 
                SendSingleGainXPEvent(matchType, BATTLE_PASS_XP_SOURCES.RANK, (int)gameEndedPlayerData.MatchRankXp, unlockedRewardString, newlyAchievedMaxTierIndex, progress, totalBPXp);
            if(gameEndedPlayerData.KillsXp!=0) 
                SendSingleGainXPEvent(matchType, BATTLE_PASS_XP_SOURCES.KILLS, (int)gameEndedPlayerData.KillsXp, unlockedRewardString, newlyAchievedMaxTierIndex, progress, totalBPXp);
            if(gameEndedPlayerData.KillStreakXp!=0) 
                SendSingleGainXPEvent(matchType, BATTLE_PASS_XP_SOURCES.KILLSTREAK, (int)gameEndedPlayerData.KillStreakXp, unlockedRewardString, newlyAchievedMaxTierIndex, progress, totalBPXp);
            if(gameEndedPlayerData.FirstWinXp!=0) 
                SendSingleGainXPEvent(matchType, BATTLE_PASS_XP_SOURCES.FIRST_WIN_OF_DAY, (int)gameEndedPlayerData.FirstWinXp, unlockedRewardString, newlyAchievedMaxTierIndex, progress, totalBPXp);
            if(gameEndedPlayerData.FirstMatchXp!=0) 
                SendSingleGainXPEvent(matchType, BATTLE_PASS_XP_SOURCES.FIRST_MATCH_OF_DAY, (int)gameEndedPlayerData.FirstMatchXp, unlockedRewardString, newlyAchievedMaxTierIndex, progress, totalBPXp);
        }

        private void SendSingleGainXPEvent(MatchmakingGameMode matchType, string xpSource, int xpAmount, string rewardUnlockedString, int maxUnlockedMilestoneIndex, PlayerBattlePassProgress progress, int totalBPXp)
        {
            // Tracking
            List<object> values = GetEventInfosStorage();
            values.Add(DNAEventParams.BP_POINTS_EARNED_XP_AMOUNT);
            values.Add(xpAmount);
            values.Add(DNAEventParams.BP_POINTS_EARNED_XP_SOURCE);
            values.Add(xpSource);
            values.Add(DNAEventParams.BP_MILESTONE_INDEX);
            values.Add(maxUnlockedMilestoneIndex + 1);
            values.Add(DNAEventParams.BP_POINTS_EARNED_REWARD_UNLOCKED);
            values.Add(rewardUnlockedString);
            values.Add(DNAEventParams.BP_SEASON_ID);
            values.Add(progress.Id);
            values.Add(DNAEventParams.BP_IS_PREMIUM);
            values.Add(progress.PremiumPassPurchased);
            values.Add(DNAEventParams.BP_POINTS_EARNED_MATCH_TYPE);
            values.Add(matchType.ToString());
            values.Add(DNAEventParams.BP_TOTAL_XP);
            values.Add(totalBPXp);
            values.Add(DNAEventParams.LIMITED_TIME_EXPERIENCE_ACTIVE);
            values.Add(LimitedTimeExperienceService.IsEventActive());
            
            SendTrackingEvent(TrackingThirdParty.DNA, DNAEventNames.BATTLEPASS_POINTS_EARNED, values);
        }
        
        /// <summary>
        /// requirement reference: https://mdc-tomcat-jira148.ubisoft.org/jira/browse/LAS-1159
        /// adding player.progression event on every time player gain xp in battlepass
        /// PS: if no newly achieved tier then no DNA event will be sent
        /// </summary>
        /// <param name="matchTotalXp"></param>
        public void SendTrackingEvent_PlayerProgression(int matchTotalXp)
        {
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            SendPlayerProgressionEvent(DNAProgressionEventNames.BATTLEPASS, (progress.XpEarned + matchTotalXp).ToString(), progress.Id);
        }
        
        public void SendTrackingEvent_ClaimReward(bool isPremium, string rewardSettingName, int count, int milestoneIndex)
        {
            //reference: https://confluence.ubisoft.com/pages/viewpage.action?pageId=2607108185
            //send by each reward claimed
            StringBuilder stringBuilder = new StringBuilder();
            stringBuilder.Append(rewardSettingName);
            stringBuilder.Append(':'); //keeping only ':' to keep key/value structure, as we cannot send json string in attribute value currently
            stringBuilder.Append(count);
            
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            // Tracking
            List<object> values = GetEventInfosStorage();
            values.Add(DNAEventParams.BP_MILESTONE_INDEX);
            values.Add(milestoneIndex + 1);
            values.Add(DNAEventParams.BP_POINTS_REWARD_CLAIMED_REWARDS);
            values.Add(stringBuilder.ToString());
            values.Add(DNAEventParams.BP_SEASON_ID);
            values.Add(progress.Id);
            values.Add(DNAEventParams.BP_IS_PREMIUM);
            values.Add(isPremium);
            values.Add(DNAEventParams.BP_TOTAL_XP);
            values.Add(progress.XpEarned);
            values.Add(DNAEventParams.LIMITED_TIME_EXPERIENCE_ACTIVE);
            values.Add(LimitedTimeExperienceService.IsEventActive());
            
            SendTrackingEvent(TrackingThirdParty.DNA, DNAEventNames.BATTLEPASS_REWARD_CLAIMED, values);
        }

        public void SendTrackingEvent_ClaimAllReward(List<BattlePassRewardData> claimedRewardDatas)
        {
            foreach (BattlePassRewardData reward in claimedRewardDatas)
            {
                SendTrackingEvent_ClaimReward(reward.IsPremium, reward.RewardSettingName, reward.Count, reward.MilestoneIndex);
            }
        }

        public void SendTrackingEvent_BattlePassPurchased()
        {
            //Hard coding currency because there's no other currencies option to purchase
            string currencyName = "EdenCredits";
            string currencyType = "PremiumCurrency";
            ulong currencyId = CurrencySettings.PREMIUM_CURRENCY_ID;

            PlayerCurrency[] playerCurrencies = GetCurrencies();

            //Gets the premium currency balance
            float balance = 0f;
            foreach (PlayerCurrency playerCurrency in playerCurrencies)
            {
                if (playerCurrency.Id == currencyId)
                {
                    balance = playerCurrency.Amount;
                    break;
                }
            }
    
            uint cost = CurrentBattlePassTemplatesSettings.PremiumPassCost;        
            
            PlayerBattlePassProgress progress = GetPlayerBattlePassProgress();
            
            // Tracking
            List<object> values = GetEventInfosStorage();
            values.Add(DNAEventParams.BP_SEASON_ID);
            values.Add(progress.Id);
            values.Add(DNAEventParams.BP_MILESTONE_INDEX);
            values.Add(GetMaxUnlockedTierIndex() + 1);
            values.Add(DNAEventParams.BP_PREMIUM_PURCHASED_CURRENCY);
            values.Add(currencyName);
            values.Add(DNAEventParams.BP_PREMIUM_PURCHASED_CURRENCY_TYPE);
            values.Add(currencyType);
            values.Add(DNAEventParams.BP_PREMIUM_PURCHASED_AMOUNT);
            values.Add(cost);
            values.Add(DNAEventParams.BP_PREMIUM_PURCHASED_BALANCE);
            values.Add(balance);
            values.Add(DNAEventParams.SHOP_BALANCE_BEFORE);
            values.Add(balance + cost);

            SendTrackingEvent(TrackingThirdParty.DNA, DNAEventNames.BATTLEPASS_PREMIUM_PURCHASE, values);
        }

        #region DedSecHackEvent
        public bool IsDedSecHackOngoing()
        {
            DateTime currentServerTime = GetUTCDateTime();
            BattlePassSpecialEventScheduleData specialEventScheduleData = GetBattlePassScheduleSettings().SpecialEventSchedule;
            
            if (specialEventScheduleData == null)
            {
                GlobalLogger.Info("BattlePassSpecialEvent", "There are no setting of special event schedule in live content config.");
                return false;
            }
            
            if (String.IsNullOrEmpty(specialEventScheduleData.StartTime))
            {
                GlobalLogger.Error("BattlePassSpecialEvent", "DateTime not setup correctly in live content config: start time is blank.");
                return false;
            }
            if (!DateTime.TryParseExact(specialEventScheduleData.StartTime, "dd/MM/yyyy HH:mm:ss", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out DateTime specialEventStartTime))
            {
                GlobalLogger.Error("BattlePassSpecialEvent", "DateTime not setup correctly in live content config: cannot be parsed to dd/MM/yyyy HH:mm:ss. Make sure it's in correct format");
                return false;
            }

            if (specialEventScheduleData.TimeSpan <= 0)
            {
                GlobalLogger.Error("BattlePassSpecialEvent", "Schedule config: time span is set <=0, please check live content config");
                return false;
            }
            
            //if server time is in between start time and end time of THIS battle pass
            if (currentServerTime > specialEventStartTime && currentServerTime < specialEventStartTime.AddSeconds(specialEventScheduleData.TimeSpan))
            {
                return true;
            }

            return false;
        }
        
        #endregion
    }
}