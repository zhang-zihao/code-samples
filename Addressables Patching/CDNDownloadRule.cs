// ************************************************************************
// File Name:   CDNDownloadRule.cs
// Purpose:     Display Rule for CDN Addressable Bundles Download
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// ************************************************************************
using Bolt.Logging.Core;
using Kodama.GameCore;
using Kodama.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using Zero.Rules.UI;
using Zero.UI;

namespace Zero.Services
{
    public class CDNDownloadRule : UIRule, IHomeScreenDefaultPanel
    {
        public override UIPanelSortingOrder SortingOrder => UIPanelSortingOrder.AlwaysOnTop;
        
        [ServiceDependency] internal CDNDownloadService m_CDNDownloadService;
        
        protected override string Scene => "CDNDownloadRule";
        protected override string PanelName => "CDNDownloadPanel";
        
        private CDNDownloadPanel m_Panel;
        
        public override void Initialize()
        {
            m_Panel = (CDNDownloadPanel)Panel;
            ActivatePanel(false);
            m_CDNDownloadService.OnCDNDownloadDetected += OnOnCDNDownloadDetected;
            m_Panel.OnCdnConsentGiven += OnCdnConsentGiven;
            m_Panel.OnCdnConsentRefused += OnCdnConsentRefused;
            m_Panel.OnReloadConfirmed += OnReloadConfirmed;
            base.Initialize();
        }

        private void OnCdnConsentRefused()
        {
            GlobalLogger.Info(RuleName, "Cdn Download is cancelled by user.");
            HideScreen();
        }

        private void OnCdnConsentGiven()
        {
            m_CDNDownloadService.OnOnCDNDownloadConfirmed();
        }

        private void OnOnCDNDownloadDetected(float downloadSize, bool isForceUpdate)
        {
            ActivatePanel(true);
            ToggleNavigation(false);
            
            m_Panel.ShowDownloadConsentScreen(m_CDNDownloadService, downloadSize, isForceUpdate);
        }

        private void OnReloadConfirmed()
        {
            HideScreen();
            m_CDNDownloadService.TriggerReload();
        }
        
        private void HideScreen()
        {
            ActivatePanel(false);
            ToggleNavigation(true);
        }

        private void ToggleNavigation(bool isActive)
        {
            EventSystem.current.sendNavigationEvents = isActive;
        }
        
        public override void Unload()
        {
            if(m_CDNDownloadService != null) m_CDNDownloadService.OnCDNDownloadDetected -= OnOnCDNDownloadDetected;
            if (m_Panel != null)
            {
                m_Panel.OnCdnConsentGiven -= OnCdnConsentGiven;
                m_Panel.OnCdnConsentRefused -= OnCdnConsentRefused;
                m_Panel.OnReloadConfirmed -= OnReloadConfirmed;
            }
            base.Unload();
        }

        //make this rule occupy the top of the queue in UIHomeScreenRule's default panels, prevents overlap
        public bool OpenPanelIfNeeded()
        {
            if (m_Panel.IsActive) return true;
            return false;
        }
    }
}