// ************************************************************************
// File Name:   HotReloadService.cs
// Purpose:     Monitoring and handling hot reload - a hot reload will force user to start from authentication step again, and do live content reload.
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// ************************************************************************

using Bolt.Logging.Core;
using Kodama.GameCore;
using Kodama.Utilities;
using UnityEngine;
using Zero.Data;
using Zero.GameClient.Services.ServiceDelegates;
#if ZERO_DEBUG
using Zero.DebugMenu;
#endif
using Zero.Model;
using Zero.Services.Application;

namespace Zero.Services
{
    [ServiceProvider(typeof(HotReloadService))]
    public class HotReloadService : GameRule
    {
        [ServiceDependency] internal CthulhuServices.GetContentVersion GetContentVersion;
        [ServiceDependency] internal FlowEventServices.RegisterFlowEvent RegisterFlowEvent;
        [ServiceDependency] internal UnityApplicationEventService UnityApplicationEventService;
        
        private string m_ContentVersionCache;
        private int m_ReloadCount = 0;
        
        public override void Initialize()
        {
            GlobalLogger.Info(RuleName, "TIME : {time}", TimerDebugUtils.GetElapsedTimeInMs());
            RegisterFlowEvent(ZeroFlowEvent.AuthenticationSucceeded, OnAuthenticationSucceeded);
            MarkInitialized();
            GlobalLogger.Info(RuleName, "Initialized TIME : {time}", TimerDebugUtils.GetElapsedTimeInMs());
        }

        public override void Unload()
        {
            base.Unload();
        }
        
        /// <summary>
        /// on Auth success cache the current live content version
        /// </summary>
        /// <param name="ev"></param>
        /// <param name="payload"></param>
        private void OnAuthenticationSucceeded(ZeroFlowEvent ev, object payload)
        {
            if (string.IsNullOrEmpty(m_ContentVersionCache))
            {
                m_ContentVersionCache = GetContentVersion();
                GlobalLogger.Info(RuleName,
                    "Caching content version at game start from CthulhuServices.GetContentVersion: {m_ContentVersionCache}, there is {m_ReloadCount} content update driven hot reloads before this",
                    m_ContentVersionCache, m_ReloadCount);
                GlobalLogger.Info(RuleName, "OnAuthenticationSucceeded TIME : {time} ", TimerDebugUtils.GetElapsedTimeInMs());
            }
            GlobalLogger.Info(RuleName, "OnAuthenticationSucceeded TIME : {time}", TimerDebugUtils.GetElapsedTimeInMs());
        }

        /// <summary>
        /// reset caches on a successful reload
        /// </summary>
        private void ResetCache()
        {
            m_ContentVersionCache = "";
        }

        /// <summary>
        /// trigger and handle hot reload flow
        /// </summary>
        private void DoHotReload()
        {
            UnityApplicationEventService.RestartGame();
            ResetCache();
            m_ReloadCount++;
        }
        
        /// <summary>
        /// check if reload is needed on each SyncHomeWithData, if needed, handle the reload
        /// </summary>
        /// <param name="syncData">SyncHomeWithData's data</param>
        /// <returns>returns boolean if reload is being handled</returns>
        public void OnSyncHomeWithData(SyncData syncData)
        {
            GlobalLogger.Info(RuleName, $"SyncHome Command callback has SyncData content version as {syncData.ContentVersion}");
            
            if (!string.Equals(syncData.ContentVersion, m_ContentVersionCache))
            {
                GlobalLogger.Info(RuleName, 
                    "Triggering hot reload, launching error popup to force reload. " +
                    $"Reason: Content version is {syncData.ContentVersion}, different from last sync version: {m_ContentVersionCache}",
                    syncData.ContentVersion, m_ContentVersionCache);

                DoHotReload();
            }
            else
            {
                GlobalLogger.Info(RuleName,
                    "No need for reload " +
                    $"Content version is {syncData.ContentVersion}, same as last sync version: {m_ContentVersionCache}");
            }
        }
        
        #if ZERO_DEBUG
        /// <summary>
        /// cheat to test hot reload
        /// </summary>
        /// <param name="ctx"></param>
        [DebugMenu("Debug_HotReload", DebugCategory.GamePlay)]
        public void Debug_HotReload(DebugContext ctx)
        {
            if (!IsInitialized)
            {
                return;
            }
            
            if (GUILayout.Button("Test Hot Reload"))
            { 
                GlobalLogger.Info(RuleName, 
                    "Triggering hot reload from cheat menu. Current content version cache is {m_ContentVersionCache}", 
                    m_ContentVersionCache);
                DoHotReload();
            }
        }
        #endif
    }
}