// ************************************************************************
// File Name:   CDNDownloadPanel.cs
// Purpose:     Display Panel for CDN Addressable Bundles Download
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// ************************************************************************
using System;
using Bolt.Localization;
using Kodama.UI;
using Oryx;
using UnityEngine;
using Zero.Services;
using Bolt.Logging.Core;
using TMPro;
using UnityEngine.UI;

namespace Zero.UI
{
    public class CDNDownloadPanel : UIPanel
    {
        #region Scene References
        [SerializeField] private SimpleStateComponent m_SimpleStateComponent;
        
        [Header("DownloadConsentPopup")]
        [SerializeField] private LocalizedText m_DownloadPopupMessage;
        [SerializeField] private UINavigationElement m_ConfirmDownloadButton;
        [SerializeField] private UINavigationElement m_CancelButton;

        [Header("Download")] 
        [SerializeField] private TextMeshProUGUI m_DownloadSizeText;
        [SerializeField] private Image m_DownloadProgressBar;
        [SerializeField] private TextMeshProUGUI m_DownloadPercentageText;
        
        [Header("ReloadPopup")]
        [SerializeField] private UINavigationElement m_ReloadButton;
        #endregion
        
        public Action OnCdnConsentGiven;
        public Action OnCdnConsentRefused;
        public Action OnReloadConfirmed;
        
        private CDNDownloadService _cdnDownloadService;
        private float _totalDownloadSize;
        
        private const string ANIM_STATE_CONSENT_POPUP = "showPopup";
        private const string ANIM_STATE_DOWNLOAD = "showDownload";
        private const string ANIM_STATE_RELOAD_POPUP = "showReloadPopup";
        
        private const string ANIM_STATE_FORCE_UPDATE_TRUE = "isForceUpdateTrue";
        private const string ANIM_STATE_FORCE_UPDATE_FALSE = "isForceUpdateFalse";

        protected override void Initialize()
        {
            base.Initialize();
            m_ConfirmDownloadButton.OnClick += OnDownloadConsentGiven;
            m_CancelButton.OnClick += OnDownloadCancel;
            m_ReloadButton.OnClick += OnReloadConfirmedClicked;
        }

        public void ShowDownloadConsentScreen(CDNDownloadService cdnDownloadService, float downloadSizeMb, bool isForceUpdate)
        {
            if (_cdnDownloadService == null)
            {
                _cdnDownloadService = cdnDownloadService;
                _cdnDownloadService.OnCDNDownloadProgressed += CdnDownloadServiceOnOnCDNDownloadProgressed;
                _cdnDownloadService.OnCDNDownloadCompleted += CdnDownloadServiceOnOnCDNDownloadCompleted;
            }
            RefreshConsentPopup(downloadSizeMb, isForceUpdate);
            SwapPanel(CDNDownloadPanelState.Popup);
            
        }

        private void CdnDownloadServiceOnOnCDNDownloadCompleted()
        {
            RefreshDownloadScreenPercentage(_totalDownloadSize, _totalDownloadSize);
            
            //SwapPanel(CDNDownloadPanelState.ReloadPopup);
        }

        private void CdnDownloadServiceOnOnCDNDownloadProgressed(float completedSizeInMb, float totalMb)
        {
            _totalDownloadSize = totalMb;
            RefreshDownloadScreenPercentage(completedSizeInMb, totalMb);
        }

        public void OnDownloadConsentGiven(UINavigationElement button)
        {
            RefreshDownloadScreen();
            OnCdnConsentGiven.Invoke();
            SwapPanel(CDNDownloadPanelState.Download);
        }
        
        public void OnDownloadCancel(UINavigationElement button)
        {
            OnCdnConsentRefused?.Invoke();
        }
        
        public void OnReloadConfirmedClicked(UINavigationElement button)
        {
            OnReloadConfirmed?.Invoke();
        }

        private void SwapPanel(CDNDownloadPanelState state)
        {
            switch (state)
            {
                case CDNDownloadPanelState.Popup:
                    m_SimpleStateComponent.PlayState(ANIM_STATE_CONSENT_POPUP);
                    break;
                case CDNDownloadPanelState.Download:
                    m_SimpleStateComponent.PlayState(ANIM_STATE_DOWNLOAD);
                    break;
                case CDNDownloadPanelState.ReloadPopup:
                    m_SimpleStateComponent.PlayState(ANIM_STATE_RELOAD_POPUP);
                    break;
            }
        }

        private void RefreshConsentPopup(float downloadSizeMb, bool isForceUpdate)
        {
            m_DownloadPopupMessage.SetLocalizedTextWithArgs("CDN_DOWNLOAD_SIZE_MESSAGE", downloadSizeMb);
            m_SimpleStateComponent.PlayState(isForceUpdate? ANIM_STATE_FORCE_UPDATE_TRUE: ANIM_STATE_FORCE_UPDATE_FALSE);
        }
        
        private void RefreshDownloadScreen()
        {
            m_DownloadProgressBar.fillAmount = 0f;
            m_DownloadSizeText.SetText("");
            m_DownloadPercentageText.SetText("0%");
        }

        private void RefreshDownloadScreenPercentage(float completedSizeMb, float totalMb)
        {
            GlobalLogger.Debug("CDNDownloadPanel",  "RefreshDownloadScreenPercentage completedSizeMb" + completedSizeMb);
            float percentage = completedSizeMb / totalMb;
            m_DownloadProgressBar.fillAmount = completedSizeMb / totalMb;
            m_DownloadSizeText.SetText(completedSizeMb.ToString("F1") + "MB/" + totalMb.ToString("F1")+ "MB");
            m_DownloadPercentageText.SetText(Mathf.RoundToInt(percentage * 100) + "%");
        }

        protected override void Dispose()
        {
            if (_cdnDownloadService != null)
            {
                _cdnDownloadService.OnCDNDownloadProgressed -= CdnDownloadServiceOnOnCDNDownloadProgressed;
                _cdnDownloadService.OnCDNDownloadCompleted -= CdnDownloadServiceOnOnCDNDownloadCompleted;
                _cdnDownloadService = null;
            }
            m_ConfirmDownloadButton.OnClick -= OnDownloadConsentGiven;
            m_CancelButton.OnClick -= OnDownloadCancel;
            m_ReloadButton.OnClick -= OnReloadConfirmedClicked;
            base.Dispose();
        }
    }

    public enum CDNDownloadPanelState
    {
        Popup,
        Download,
        ReloadPopup
    }
}