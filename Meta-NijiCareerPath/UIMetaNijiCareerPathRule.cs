// ************************************************************************
// File Name:   UIMetaNijiCareerPathRule.cs
// Purpose:     NijiCareerPath Landing Page's UI Rule
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// ************************************************************************

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Bolt.Logging.Core;
using Kodama.GameCore;
using Kodama.Injection;
using Kodama.UI;
using Zero.Character.Generator;
using Zero.Content;
using Zero.Data;
using Zero.Data.InventoryItems;
using Zero.GameClient.Services.ServiceDelegates;
using Zero.LiveContent.Settings;
using Zero.Operations;
using Zero.Rules.Multiplayer;
using Zero.Rules.UI.MetaPages;
using Zero.Services;
using Zero.Setting;
using Zero.UI;

namespace Zero.Rules.UI
{
    public class UIMetaNijiCareerPathRule : UIMetaRule
    {
        protected override string Scene => "UIMetaNijiCareerPathRule";
        protected override string PanelName => "UIMetaNijiCareerPathPanel";
        
        [ServiceDependency] internal UniversalTimeServices.GetUTCDateTime GetUTCDateTime;
        [ServiceDependency] internal NijiCareerPathService NijiCareerPathService;
        [ServiceDependency] internal CthulhuServices.GetPlayerCareerPathProgress GetPlayerCareerPathProgress;
        [ServiceDependency] internal CthulhuServices.GetUserName GetUserName;
        [ServiceDependency] internal InputService m_InputService;
        [ServiceDependency] internal LimitedInventoryService LimitedInventoryService;
        [ServiceDependency] internal CthulhuServices.GetUserId GetUserId;
        [ServiceDependency] internal CthulhuServices.GetPlayerProfile GetPlayerProfile;
        
        [RuleDependency] internal UIMetaProfileRule m_UIMetaProfileRule;
        [RuleDependency] internal HomeScreen3DViewRule m_HomeScreen3DViewRule;
        [RuleDependency] internal UIDialogPopupRule m_Dialog;
        [RuleDependency] internal MatchmakingRule m_MatchmakingRule;
        
        [ContentDependency] internal ContentSelectors.GetNijiCareerPathSettings GetNijiCareerPathSettings;
        [ContentDependency] internal ContentSelectors.GetNijiCareerPathDivisionSettings GetNijiCareerPathDivisionSettings;
        
        [InjectDependencies] internal CosmeticHelper m_UICosmeticHelper = new CosmeticHelper();
        [InjectDependencies] internal UIRewardsHelper m_UIRewardsHelper = new UIRewardsHelper();

        public bool IsNijiCareerPathDisabled => GetNijiCareerPathSettings().DisableFeature;
        
        private UIMetaNijiCareerPathPanel m_Panel;
        private bool m_Initialized = false;
        private DateTime m_PlayerCreationDate = DateTime.MinValue;
        
        public override void Initialize()
        {
            if (IsNijiCareerPathDisabled)
            {
                base.Initialize();
                return;
            }
            
            m_Panel = (UIMetaNijiCareerPathPanel)Panel;
            base.Initialize();
            
            m_InputService.OnDeviceChange += OnDeviceChange;
            m_Panel.OnActivationEvent += OnPanelActivation;
            m_UICosmeticHelper.RegisterToItemEquippedEvent(OnInventoryItemEquipped);
            long playerId = GetUserId();
            GetPlayerProfile(playerId, profile =>
            {
                m_PlayerCreationDate = profile.CreateDate;
            } );
            
            // Auto-open panel on back to home
            TryReopenOnBackToHome(UIPanelGroupId.MetaNijiCareerPath);
        }

        public override void Unload()
        {
            if (IsNijiCareerPathDisabled)
            {
                base.Unload();
                return;
            }
            
            base.Unload();
            
            m_InputService.OnDeviceChange -= OnDeviceChange;
            m_Panel.OnActivationEvent -= OnPanelActivation;
            if (m_UICosmeticHelper != null)
            {
                m_UICosmeticHelper.UnregisterFromItemEquippedEvent(OnInventoryItemEquipped);
            }
        }

        /// <summary>
        /// On panel show, get messages
        /// </summary>
        /// <param name="callback">The callback from the panel</param>
        private void OnPanelActivation(UIPanelActivationCallback callback)
        {
            CharacterShowcaseController characterController = m_HomeScreen3DViewRule.GetCharacterShowcaseController();
            if (callback == UIPanelActivationCallback.ShowStart)
            {
                EnableNavigationActions();
                if(characterController != null) characterController.IsVisible = false;
                
                if (m_Initialized)
                {
                    m_Panel.OnPanelReopen();
                    EnableNavigationActions();
                    return;
                }
                
                SetupPanel();
            }
            else if(callback ==  UIPanelActivationCallback.HideStart)
            {
                DisableNavigationActions();
                if(characterController != null) characterController.IsVisible = true;
            }
        }

        /// <summary>
        /// Gets all the corresponding data to setup the panels
        /// </summary>
        private void SetupPanel()
        {
            string userName = CharacterNameOperations.StripCharacterName(GetUserName());
            
            PlayerCareerPath careerPathServerData = GetPlayerCareerPathProgress();
            
            List<UINijiCareerPathDivisionTabContentData> tabDataList = new List<UINijiCareerPathDivisionTabContentData>();

            foreach (KeyValuePair<string, CareerPathDivision> pair in careerPathServerData.Divisions)
            {
                List<UIMetaNijiCareerPathChallengeListItemData> challengeListItemDatas =
                    new List<UIMetaNijiCareerPathChallengeListItemData>();
                NijiCareerPathDivisionSettings divisionSettings = GetNijiCareerPathDivisionSettings(pair.Key);
                if (divisionSettings == null)
                {
                    GlobalLogger.Error(RuleName, "Division setting with name {pair.Key} is not found.", pair.Key);
                    continue;
                }

                int challengeIndex = 0;
                foreach (NijiCareerPathChallenge challengeConfigData in divisionSettings.Challenges)
                {
                    CareerPathChallenge challengeServerData = null;
                    if (challengeIndex < pair.Value.Challenges.Count)
                    {
                        challengeServerData = pair.Value.Challenges[challengeIndex];
                    }

                    UIMetaNijiCareerPathChallengeListItemData data = new UIMetaNijiCareerPathChallengeListItemData();
                    data.DivisionSettingName = pair.Key;
                    data.ChallengeIndex = challengeIndex;
                    data.TitleKey = challengeConfigData.TitleLocKey;

                    //get objective list
                    List<UINijiCareerPathObjectiveData> objectiveItemDatas = new List<UINijiCareerPathObjectiveData>();
                    List<UIMetaMissionsRewardData> rewardDatas = new List<UIMetaMissionsRewardData>();
                    int starsEarnedInChallenge = 0;
                    int objectiveIndex = 0;
                    foreach (MissionSettings objectiveConfig in challengeConfigData.Objectives)
                    {
                        UINijiCareerPathObjectiveData objectiveItemData = new UINijiCareerPathObjectiveData();
                        objectiveItemData.ObjectiveSettingData = objectiveConfig;
                        if (challengeServerData != null)
                        {
                            if (objectiveIndex < challengeServerData.Objectives.Count)
                            {
                                if (challengeServerData.Objectives[objectiveIndex].IsClaimed)
                                {
                                    objectiveItemData.IsStarEarned = true;
                                    starsEarnedInChallenge++;
                                }
                            }
                            else
                            {
                                objectiveItemData.IsStarEarned = false;
                            }

                            objectiveItemDatas.Add(objectiveItemData);
                            foreach(Reward reward in objectiveConfig.Rewards) 
                                rewardDatas.Add(m_UIRewardsHelper.GetMissionRewardData(reward));
                            objectiveIndex++;
                        }

                        data.Objectives = objectiveItemDatas;
                        data.Rewards = rewardDatas;
                        if (challengeServerData != null)
                        {
                            data.StarsEarned = starsEarnedInChallenge;
                            data.IsLocked = false;
                        }
                        else
                        {
                            data.StarsEarned = 0;
                            data.IsLocked = true;
                        }
                    } 
                    challengeListItemDatas.Add(data);
                    challengeIndex++;
                }

                UINijiCareerPathDivisionTabContentData tabData = new UINijiCareerPathDivisionTabContentData()
                {
                    DivisionSettingName = pair.Key,
                    Challenges = challengeListItemDatas,
                    DivisionNameLocKey = divisionSettings.TitleLocKey
                };
                tabDataList.Add(tabData);
            }

            DivisionStatus lastDivisionStatus =
                NijiCareerPathService.GetDivisionStatus(GetNijiCareerPathSettings().DivisionsSettingNames[^1]);
            bool isLastDivisionCompleted = lastDivisionStatus == DivisionStatus.Completed ||
                                           lastDivisionStatus == DivisionStatus.Prestige;
            //add empty tab at end if all are displayed
            if (tabDataList.Count == GetNijiCareerPathSettings().DivisionsSettingNames.Count && isLastDivisionCompleted)
            {
                UINijiCareerPathDivisionTabContentData tabData = new UINijiCareerPathDivisionTabContentData()
                {
                    DivisionSettingName = "coming_soon",
                    IsEmptyTabAtEnd = true
                };
            
                tabDataList.Add(tabData);
            }
            
            bool isBackFromMatch = false;
            int gainStarsCount = 0;
            bool isNewlyCompleted = false;
            bool isNewlyPrestiged = false;
            OngoingNijiCareerPathChallengeData ongoingChallengeData =
                NijiCareerPathService.OngoingChallengeData;
            
            if (ongoingChallengeData != null)
            {
                string ongoingDivision = ongoingChallengeData.DivisionSettingName;
                isBackFromMatch = true;
                
                //compare if any progress in the ongoingchallengedata
                PlayerCareerPath ongoingChallengeDataBeforeMatch = ongoingChallengeData.ProgressBeforeMatch;
                int previousStars = 0;
                foreach (CareerPathObjective objective in ongoingChallengeDataBeforeMatch.Divisions[ongoingDivision].Challenges[ongoingChallengeData.ChallengeIndex].Objectives)
                {
                    if (objective.IsClaimed)
                        previousStars++;
                }

                int nowStars = 0;
                foreach (CareerPathObjective objective in careerPathServerData.Divisions[ongoingDivision].Challenges[ongoingChallengeData.ChallengeIndex].Objectives)
                {
                    if (objective.IsClaimed)
                        nowStars++;
                }
                
                gainStarsCount = nowStars - previousStars;

                if (ongoingChallengeDataBeforeMatch.Divisions[ongoingDivision].Status == DivisionStatus.InProgress)
                {
                    if (careerPathServerData.Divisions[ongoingDivision].Status == DivisionStatus.Completed)
                    {
                        isNewlyCompleted = true;
                    }
                }
                
                if (ongoingChallengeDataBeforeMatch.Divisions[ongoingDivision].Status == DivisionStatus.Completed)
                {
                    if (careerPathServerData.Divisions[ongoingDivision].Status == DivisionStatus.Prestige)
                    {
                        isNewlyPrestiged = true;
                    }
                }
            }
            
            //create panel data
            UIMetaNijiCareerPathPanelData panelData = new UIMetaNijiCareerPathPanelData
            {
                CareerPathRule = this,
                NijiCareerPathService = NijiCareerPathService,
                UserName = userName,
                DivisionTabDatas = tabDataList,
                IsBackFromOngoingProgress = isBackFromMatch,
                OngoingDivisionSettingName = NijiCareerPathService.OngoingChallengeData != null? NijiCareerPathService.OngoingChallengeData.DivisionSettingName:"",
                OngoingChallengeIndex = NijiCareerPathService.OngoingChallengeData?.ChallengeIndex ?? -1,
                NewlyGainedStarsCount = gainStarsCount,
                IsNewlyCompleted = isNewlyCompleted,
                IsNewlyPrestiged = isNewlyPrestiged,
                EnlistmentTime = m_PlayerCreationDate.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
            };
            
            NijiCareerPathService.OngoingChallengeData = null;

            m_Panel.Setup(panelData);
            InitializeProfilePicture();

            m_Initialized = true;
        }

        #region Input
        private void OnTabNavigationLeftPerformed()
        {
            m_Panel.TryNavigateLeft();
        }

        private void OnTabNavigationRightPerformed()
        {
            m_Panel.TryNavigateRight();
        }
        
        public void EnableNavigationActions()
        {
            UIService.OnTabNavigationRightPerformed += OnTabNavigationRightPerformed;
            UIService.OnTabNavigationLeftPerformed += OnTabNavigationLeftPerformed;
            EnableNavigation(true);
        }

        public void DisableNavigationActions()
        {
            UIService.OnTabNavigationRightPerformed -= OnTabNavigationRightPerformed;
            UIService.OnTabNavigationLeftPerformed -= OnTabNavigationLeftPerformed;
            EnableNavigation(false);
        }
        private void OnDeviceChange()
        {
            m_Panel.RefreshInputDeviceDisplay(m_InputService.IsUsingGamepad);
        }

        #endregion

        #region ProfilePicture
        
        private void InitializeProfilePicture()
        {
            InventoryItem profilePictureItem = m_UICosmeticHelper.GetEquippedItemInTypes(InventoryItemType.ProfilePicture, InventoryItemType.IDCard);
            SetProfilePicture(profilePictureItem);
        }
        
        public void SetProfilePicture(InventoryItem profileItem)
        {
            m_Panel.SetProfilePicture(profileItem, m_UICosmeticHelper);
        }
        
        private void OnInventoryItemEquipped(InventoryItem item)
        {
            if (item.Type == InventoryItemType.ProfilePicture || item.Type == InventoryItemType.IDCard)
            {
                m_Panel.SetProfilePicture(item, m_UICosmeticHelper);
                if (LimitedInventoryService.IsCacheInitialized)
                {
                    SetProfilePicture(item);
                }
            }
        }

        #endregion
        
    }
    [Serializable]
    public class LocalSaveCareerPathData
    {
        public string FirstOpenedFeatureTime = "";
    }
}