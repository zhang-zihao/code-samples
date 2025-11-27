// ************************************************************************
// File Name:   UIBattlePassHelper.cs
// Purpose:     Helper class for Battle pass
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2024 Ubisoft Abudhabi
// ************************************************************************
using System;
using System.Collections.Generic;
using Assets.Zero.Scripts;
using Bolt.Logging.Core;
using Kodama.GameCore;
using Kodama.UI;
using Plugins.Zero.View;
using UnityEngine;
using Zero.Content;
using Zero.LiveContent.Settings;
using Zero.LiveContent.ViewDescriptors;
using Zero.Model.Meta;
using Zero.Services;
using Zero.UI;

namespace Zero.Rules.UI.MetaPages
{
    public class UIBattlePassHelper
    {
        private const float TIMER_OVER_DURATION = 0.25f;
        private const float TIMER_OUT_DURATION = 3f;

        [ServiceDependency]
        private BattlePassService m_BattlePassService;
        [ServiceDependency]
        private NotificationBadgeService m_NotificationBadgeService;
        [RuleDependency(DependencyRequirement.Optional)]
        internal UIHomeScreenRule UIHomeScreenRule;
        [RuleDependency(DependencyRequirement.Optional)]
        internal UIMetaBattlePassRule UIMetaBattlePassRule;
        [RuleDependency]
        internal UIDialogPopupRule Dialog;
        [ContentDependency]
        internal ViewSelectors.GetLocalisationKeysViewDescriptor GetLocalisationKeysViewDescriptor;
        [ContentDependency]
        internal ContentSelectors.GetRewardSettings GetRewardSettings;
        [ContentDependency]
        internal ViewSelectors.GetCurrencyViewDescriptor GetCurrencyViewDescriptor;
        [ContentDependency]
        internal ContentSelectors.GetCurrencySettings GetCurrencySettings;

        public Action<UIBattlePassRewardData> OnRewardItemSelectedEvent;
        public Action OnBattleXPChangeEvent;
        public Action OnPremiumGranted;
        public Action OnBattlePassTimerEnd;
        public Action<bool,int> OnRewardClaimedEvent;
        public Action OnAllRewardClaimedEvent;
        public Action OnSyncHomeCompleteEvent;

        public List<UIBattlePassRewardElement> RewardElements = new List<UIBattlePassRewardElement>();

        public UIMetaBattlePassPanel BattlePassPanel;

        private int m_HighligtedIndex = -1;

        private const string GENERIC_OK_KEY = "GENERIC_OK";

        /// <summary>
        /// opens purchase premium panel
        /// </summary>
        /// <param name="button"></param>
        public void OpenPurchasePremiumPanel(UINavigationElement button = null)
        {
            GlobalLogger.Info("BattlePassHelper", "OpenPurchasePremiumPanel");
            int cost = (int)m_BattlePassService.CurrentBattlePassTemplatesSettings.PremiumPassCost;
            GlobalLogger.Info("BattlePassHelper", "OpenPurchasePremiumPanel opening with cost: {cost}", cost);
            UIMetaBattlePassRule.OpenPurchasePremiumPassPanel(cost);
        }

        public void ClaimAllRewards(UINavigationElement button)
        {
            button.SelectableElement.interactable = false;
            m_BattlePassService.ClaimUnlockedRewardsAsync(GetCurrentBattlePassId(),result =>
            {
                if (result != null)
                {
                    OnAllRewardClaimedEvent?.Invoke();
                    //show panel
                    UIMetaBattlePassRule.ShowClaimedRewards(result);
                    m_BattlePassService.SendTrackingEvent_ClaimAllReward(result);
                }
                button.SelectableElement.interactable = true;
            });
        }
        
        /// <summary>
        /// call command to get premium granted for this battle pass version
        /// </summary>
        /// <returns></returns>
        public bool CheatGrantPremium()
        {
            UIMetaBattlePassRule.Debug_AssignPremiumBattlePassAsync(GetCurrentBattlePassId(),result =>
            {
                if ((bool)result)
                {
                    OnPremiumGranted?.Invoke();
                }
            });

            return true;
        }

        public void OnPanelActivation(UIPanelActivationCallback callback)
        {
            BattlePassPanel.CancelTimer();
        }

        /// <inheritdoc cref="BattlePassService.HasAnyRewardToClaim" />
        public bool CheckAvialableRewardsStatus()
        {
            return m_BattlePassService.HasAnyRewardToClaim();
        }
        
        /// <inheritdoc cref="BattlePassService.GetUnclaimedRewardsCount" />
        public int GetUnclaimedRewardsCount()
        {
            if (!IsBattlePassActive()) return 0;
            return m_BattlePassService.GetUnclaimedRewardsCount();
        }

        public void RefreshClaimAllBadge()
        {
            if (!IsBattlePassActive()) return;
            int badgeCount = GetUnclaimedRewardsCount();
            m_NotificationBadgeService.AddBadge(BadgeIdentifiers.BATTLEPASS_CLAIMALL_BUTTON).SetActiveBadges(badgeCount);
        }

        /// <summary>
        /// get from server if certain reward is claimed
        /// </summary>
        /// <param name="tierIndex">milestone index starts from 0</param>
        /// <param name="isPremium"></param>
        /// <returns></returns>
        public bool CheckRewardClaimStatus(int tierIndex, bool isPremium)
        {
            return m_BattlePassService.IsRewardClaimed(tierIndex, isPremium);
        }

        /// <summary>
        /// check if any battle pass version active
        /// </summary>
        /// <returns></returns>
        public bool IsBattlePassActive()
        {
            return m_BattlePassService.CurrentBattlePassScheduleData != null;
        }

        /// <summary>
        /// get milestone unlock status for current battle pass version
        /// </summary>
        /// <param name="tierIndex">milestone index starts from 0</param>
        /// <returns></returns>
        public bool IsTierUnlocked(int tierIndex)
        {
            return m_BattlePassService.IsTierUnlocked(tierIndex);
        }

        /// <summary>
        /// Get this tier's already gained xp from player progress
        /// </summary>
        /// <returns>gained xp for the tier</returns>
        public int GetThisTierGainedXP()
        {
            return m_BattlePassService.GetCurrentTierXP();
        }

        /// <summary>
        /// Get tier's premium reward sprite
        /// </summary>
        /// <param name="tierIndex"> milestone index </param>
        /// <returns>gained xp for the tier</returns>
        public Sprite GetTierPremiumRewardIconSprite(UIRewardsHelper helper, int tierIndex)
        {
            BattlePassTemplatesSettings templatesSettings = m_BattlePassService.CurrentBattlePassTemplatesSettings;
            
            BattlePassReward rewardData = templatesSettings.Milestones[tierIndex].PremiumReward;

            if (string.IsNullOrEmpty(rewardData.RewardSettingName))
            { 
                //Tier does not have a premium reward, get the free reward instead
                rewardData = templatesSettings.Milestones[tierIndex].FreeReward;
                
                //If free reward is also empty, returns null
                if (string.IsNullOrEmpty(rewardData.RewardSettingName))
                    return null;
            }
            
            RewardSettings rewardSettings = GetRewardSettings(rewardData.RewardSettingName);
            
            if (rewardSettings == null)
            {
                GlobalLogger.Error(nameof(UIRewardsHelper), "Could not fetch reward setting {0}", rewardData.RewardSettingName);
                return null;
            }
            
            return helper.GetRewardIcon(rewardData.RewardType, rewardSettings);
        }
        
        /// <summary>
        /// Get tier's result screen display reward(if premium exist, if not, reward will be free reward of the tier)'s hack status, for dedsec hack event
        /// </summary>
        /// <param name="tierIndex"> milestone index </param>
        /// <returns>gained xp for the tier</returns>
        public bool GetTierResultScreenDisplayRewardHackStatus(int tierIndex)
        {
            if (m_BattlePassService == null || !m_BattlePassService.IsDedSecHackOngoing()) return false;
            
            BattlePassTemplatesSettings templatesSettings = m_BattlePassService.CurrentBattlePassTemplatesSettings;

            bool isHacked = false;
            BattlePassReward rewardData = templatesSettings.Milestones[tierIndex].PremiumReward;
            isHacked = templatesSettings.Milestones[tierIndex].IsPremiumRewardHacked;

            if (string.IsNullOrEmpty(rewardData.RewardSettingName))
            { 
                //Tier does not have a premium reward, get the free reward instead
                rewardData = templatesSettings.Milestones[tierIndex].FreeReward;
                isHacked = templatesSettings.Milestones[tierIndex].IsFreeRewardHacked;
                
                //If free reward is also empty, returns null
                if (string.IsNullOrEmpty(rewardData.RewardSettingName))
                    return false;
            }

            return isHacked;
        }

        /// <summary>
        /// Get tier's premium reward sprite
        /// </summary>
        /// <param name="tierIndex"> milestone index </param>
        /// <returns>gained xp for the tier</returns>
        public Sprite GetTierPremiumRewardRaritySprite(UIRewardsHelper helper, int tierIndex)
        {
            BattlePassTemplatesSettings templatesSettings = m_BattlePassService.CurrentBattlePassTemplatesSettings;
            BattlePassReward rewardData = templatesSettings.Milestones[tierIndex].PremiumReward;
            
            if (string.IsNullOrEmpty(rewardData.RewardSettingName))
            { 
                //Tier does not have a premium reward, get the free reward instead
                rewardData = templatesSettings.Milestones[tierIndex].FreeReward;
                
                //If free reward is also empty, returns null
                if (string.IsNullOrEmpty(rewardData.RewardSettingName))
                    return null;
            }
            
            RewardSettings rewardSettings = GetRewardSettings(rewardData.RewardSettingName);
            
            if (rewardSettings == null) return null;
            if (rewardData.RewardType == MetaElementType.InventoryItem)
            {
                return helper.GetRewardRarity(rewardSettings);
            }
            return null;
        }

        /// <summary>
        /// Get this tier's cap xp from live content
        /// </summary>
        /// <returns>cap xp for the tier</returns>
        public int GetThisTierMaxXP()
        {
            List<BattlePassMilestone> configBattlePassMilestones = m_BattlePassService
                .CurrentBattlePassTemplatesSettings
                .Milestones;
            int targetTierIndex = m_BattlePassService.GetMaxUnlockedTierIndex() + 1;
            
            if(targetTierIndex == 0) 
                return (int)configBattlePassMilestones[targetTierIndex].BattleXpRequirement;
            if (targetTierIndex >= configBattlePassMilestones.Count)
                return (int)(configBattlePassMilestones[^1].BattleXpRequirement - configBattlePassMilestones[^2].BattleXpRequirement);
            return (int)(configBattlePassMilestones[targetTierIndex].BattleXpRequirement - configBattlePassMilestones[targetTierIndex-1].BattleXpRequirement);
        }

        /// <summary>
        /// Get tier's cap xp from live content
        /// </summary>
        /// <param name="targetTierIndex"> milestone index </param>
        /// <returns>cap xp for the tier</returns>
        public int GetTierMaxXP(int targetTierIndex)
        {
            List<BattlePassMilestone> configBattlePassMilestones = m_BattlePassService
                .CurrentBattlePassTemplatesSettings
                .Milestones;
            
            if(targetTierIndex == 0) 
                return (int)configBattlePassMilestones[targetTierIndex].BattleXpRequirement;
            if (targetTierIndex >= configBattlePassMilestones.Count)
                return (int)(configBattlePassMilestones[^1].BattleXpRequirement - configBattlePassMilestones[^2].BattleXpRequirement);
            return (int)(configBattlePassMilestones[targetTierIndex].BattleXpRequirement - configBattlePassMilestones[targetTierIndex-1].BattleXpRequirement);
        }

        /// <summary>
        /// Get this tier's display number as int (starts from 1), from player's progress
        /// </summary>
        /// <returns>tier's display number</returns>
        public int GetThisTierNumber()
        {
            int thisTierNumber = m_BattlePassService.GetMaxUnlockedTierIndex() + 1;
            return thisTierNumber;
        }

        /// <summary>
        /// Get max unlocked tier, from player's progress
        /// </summary>
        /// <returns>tier index, if no tier unlocked then -1</returns>
        public int GetMaxUnlockedTierIndex()
        {
            return m_BattlePassService.GetMaxUnlockedTierIndex();
        }
        
        /// <summary>
        /// Get max unlocked tier, from player's progress
        /// </summary>
        /// <returns>tier index, if no tier unlocked then -1</returns>
        public int GetMaxUnlockedAndUnhackedTierIndex()
        {
            int maxUnhackedTier = m_BattlePassService.GetMaxUnhackedTierIndex();
            int maxUnlock = m_BattlePassService.GetMaxUnlockedTierIndex();
            if (maxUnlock > maxUnhackedTier) return maxUnhackedTier;
            else return maxUnlock;
        }

        /// <summary>
        /// Get total tiers(milestones) count for this battle pass season
        /// </summary>
        /// <returns></returns>
        public int GetTiersCount()
        {
            return m_BattlePassService.CurrentBattlePassTemplatesSettings.Milestones.Count;
        }

        /// <summary>
        /// Get this battle pass season id
        /// </summary>
        /// <returns></returns>
        public string GetCurrentBattlePassId()
        {
            return m_BattlePassService.CurrentBattlePassScheduleData.BattlePassVersion;
        }

        /// <summary>
        /// battle pass meta descriptor holding common loc keys
        /// </summary>
        /// <returns></returns>
        public BattlePassViewDescriptor BattlePassViewDescriptor()
        {
            return m_BattlePassService.GetBattlePassViewDescriptor();
        }

        /// <summary>
        /// get the live content setup for current active battle pass
        /// </summary>
        /// <returns></returns>
        public BattlePassTemplatesSettings GetCurrentBattlePassTemplatesSettings()
        {
            return m_BattlePassService.CurrentBattlePassTemplatesSettings;
        }

        /// <summary>
        /// get this battle pass version end time in date time
        /// </summary>
        /// <returns></returns>
        public DateTime GetEndTime()
        {
            return m_BattlePassService.GetBattlePassEndTime();
        }
        
        public Timer GetTimer()
        {
            return m_BattlePassService.GetCurrentBattlePassTimer();
        }

        /// <summary>
        /// generic UIContentSchedulingContext from the project for timers usage
        /// </summary>
        /// <returns></returns>
        public UIContentSchedulingContext ContentSchedulingContext()
        {
            return m_BattlePassService.m_ContentSchedulingContext;
        }

        /// <summary>
        /// get premium status of current battle pass
        /// </summary>
        /// <returns></returns>
        public bool IsPremiumGranted()
        {
            return m_BattlePassService.GetPlayerBattlePassProgress().PremiumPassPurchased;
        }

        private bool SetHighlightedIndex(int index, bool immediate = false)
        {
            if (index == m_HighligtedIndex)
                return false;

            if (m_HighligtedIndex > -1)
                GetMetaItemElementAt(m_HighligtedIndex).SetSelected(false, immediate);

            m_HighligtedIndex = index;
            GetMetaItemElementAt(m_HighligtedIndex).SetSelected(true, immediate);
            return true;
        }

        public void OnItemOver(UINavigationElement button)
        {
            BattlePassPanel.CancelTimer();
            if (SetHighlightedIndex((int)button.UserData))
                BattlePassPanel.StartTimer(TIMER_OVER_DURATION, OnOverTimerComplete);
        }

        public void OnItemOut(UINavigationElement button)
        {
            BattlePassPanel.CancelTimer();
            if (m_HighligtedIndex == (int)button.UserData)
            {
                SetHighlightedIndex(m_HighligtedIndex);
                BattlePassPanel.StartTimer(TIMER_OUT_DURATION, OnOutTimerComplete);
            }
        }

        public void CancelItemOverTimer()
        {
            BattlePassPanel.CancelTimer(true);
        }

        private void OnOverTimerComplete()
        {
            SetSelectedIndex(m_HighligtedIndex);
        }

        private void OnOutTimerComplete()
        {
            if(GetMetaItemElementAt(m_HighligtedIndex).IsOvered)
            {
                // Renew timer when pointer is on Equip button
                BattlePassPanel.StartTimer(TIMER_OUT_DURATION, OnOutTimerComplete);
            }
            else
            {
                SetHighlightedIndex(m_HighligtedIndex);
            }
        }

        public void SetSelectedIndex(int index, bool immediate = false)
        {
            UIBattlePassRewardData toSelectRewardData = RewardElements[index].GetRewardData();
            if (toSelectRewardData != null && toSelectRewardData.IsHacked) return;
            SetHighlightedIndex(index, immediate);

            if (m_HighligtedIndex > -1)
            {
                if (OnRewardItemSelectedEvent != null && TryGetSelectedRewardData(out UIBattlePassRewardData rewardData))
                    OnRewardItemSelectedEvent(rewardData);
            }
        }

        private bool TryGetSelectedRewardData(out UIBattlePassRewardData rewardData)
        {
            rewardData = null;

            rewardData = RewardElements[m_HighligtedIndex].GetRewardData();
            return rewardData != null;
        }

        private UIMetaItemElement GetMetaItemElementAt(int index)
        {
            return RewardElements[index].RewardMetaItemElement;
        }

        public bool IsDedSecHackOngoing()
        {
            return m_BattlePassService.IsDedSecHackOngoing();
        }
    }
}
