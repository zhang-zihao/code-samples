// ************************************************************************
// File Name:   CDNDownloadService.cs
// Purpose:     Monitoring and handling CDN bundle update flow
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// ************************************************************************

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bolt.Logging.Core;
using Kodama.GameCore;
using Plugins.Zero.View;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using Zero.Content;
using Zero.Data;
using Zero.GameClient.Services.ServiceDelegates;
#if ZERO_DEBUG
using Zero.DebugMenu;
#endif
using Zero.Model;
using Zero.Services.Application;

namespace Zero.Services
{
    [ServiceProvider(typeof(CDNDownloadService))]
    public class CDNDownloadService : GameRule
    {
        [ServiceDependency] internal GameModesFlowServices.LoadFallbackSetup LoadFallbackSetup;
        [ServiceDependency] internal GameFlowService GameFlowService;
        [ServiceDependency] internal UnityApplicationEventService UnityApplicationEventService;

        public bool IsOnForceDownloadFlow = false;
        
        private const string GAME_FLOW_LOCK_REASON = "CDNForceUpdate";
        private const float BYTES_IN_MB = 1048576f; //1024*1024

        public event Action<float, bool> OnCDNDownloadDetected;
        public event Action OnNewCDNDownload;
        public event Action<float, float> OnCDNDownloadProgressed;
        public event Action OnCDNDownloadCompleted;

        private List<object> _keysToDownload = new List<object>();
        
        public override void Initialize()
        {
            MarkInitialized();
        }

        public void OnOnCDNDownloadConfirmed()
        {
            DownloadAndUpdateCDNCatalogs(_keysToDownload);
        }

        private void ContentManagerServiceOnCDNUpdateDetected(List<object> keysToDownLoad, float sizeInMb, bool isForceUpdate)
        {
            if (isForceUpdate)
            {
                IsOnForceDownloadFlow = true;
                GameFlowService.AddLock(GAME_FLOW_LOCK_REASON);
            }
            OnCDNDownloadDetected?.Invoke(sizeInMb, isForceUpdate);
            _keysToDownload = keysToDownLoad;
        }
                
#if ZERO_DEBUG
        /// <summary>
        /// cheat to check CDN update manually
        /// </summary>
        /// <param name="ctx"></param>
        [DebugMenu("CDN", DebugCategory.Debug)]
        public async void CheckCDNUpdate_Debug(DebugContext ctx)
        {
            if (!IsInitialized)
            {
                return;
            }

            if (GUILayout.Button("Check CDN Update"))
            {
                await CheckForAddressablesUpdate(false);
            }
        }
#endif

        /// <summary>
        /// Run this to pre-download some of the bundles forcefully on start homescreen loading
        /// </summary>
        public async Task PreDownloadStartupKeys(List<string> catalogUpdateKeys)
        {
            //Update bundle catalog only.
            //Note: if not doing the next step(Download Bundle),
            //once you run update catalog, new bundle will be auto downloaded by unity internally on next launch.
            //So if silent update CDN bundle just do UpdateCatalogs only.
            AsyncOperationHandle<List<IResourceLocator>> updateHandle = Addressables.UpdateCatalogs(catalogUpdateKeys, false);
            List<IResourceLocator> updatedLocators = await updateHandle.Task;
            Addressables.Release(updateHandle);
            
            List<object> keysInCatalogUpdate = new List<object>();
            foreach (IResourceLocator locator in updatedLocators)
                keysInCatalogUpdate.AddRange(locator.Keys);
            GlobalLogger.Info("CDN:", "[CDN Addressables] Catalog update Handle released...."+ "keysDownloaded count = " + keysInCatalogUpdate.Count);
            
            AsyncOperationHandle loadHandle = Addressables.DownloadDependenciesAsync(keysInCatalogUpdate, Addressables.MergeMode.Union, false);
            long bytesTotal = loadHandle.GetDownloadStatus().TotalBytes;
            float totalMb = bytesTotal / BYTES_IN_MB;
            while (!loadHandle.IsDone)
            {
                long bytesDone = loadHandle.GetDownloadStatus().DownloadedBytes;
                float mb = bytesDone / BYTES_IN_MB;
                OnCDNDownloadProgressed?.Invoke(mb, totalMb);
                await Task.Delay(100);
            }
            await loadHandle.Task;
            
            Addressables.Release(loadHandle);
        }
        
        /// <summary>
        /// Check from cdn url if any bundle update needs to be downloaded
        /// </summary>
        /// <param name="forceUpdate">if force update, popup will have no cancel button, otherwise user can choose to update later</param>
        /// <returns>bool if update is available</returns>
        public async Task<bool> CheckForAddressablesUpdate(bool forceUpdate)
        {
            GlobalLogger.Debug(RuleName, "[CDN Addressables] Checking for catalog updates...");
            AsyncOperationHandle<IResourceLocator> handle = Addressables.InitializeAsync(false);
            while (!handle.IsDone)
            {
                long bytesDone = handle.GetDownloadStatus().DownloadedBytes;
                long bytesTotal = handle.GetDownloadStatus().TotalBytes;
                float mb = bytesDone / BYTES_IN_MB;
                float totalMb = bytesTotal / BYTES_IN_MB;
                OnCDNDownloadProgressed?.Invoke(mb, totalMb);
                await Task.Delay(100);
            }
            await handle.Task;
            Addressables.Release(handle);
            
            GlobalLogger.Debug(RuleName, "[CDN Addressables] Checking for catalog updates...");
            AsyncOperationHandle<List<string>> checkHandle = Addressables.CheckForCatalogUpdates(false);
            await checkHandle.Task;
            GlobalLogger.Info(RuleName, "[CDN Addressables] Check catalog updates task complete...");
            
            List<string> catalogsToUpdate = checkHandle.Result;
            if (catalogsToUpdate != null && catalogsToUpdate.Count > 0)
            {
                foreach (string catalog in catalogsToUpdate)
                {
                    GlobalLogger.Debug(RuleName, "[CDN Addressables] Catalog to update: " + catalog);
                }
                
                //Update bundle catalog only.
                //Note: if not doing the next step(Download Bundle),
                //once you run update catalog, new bundle will be auto downloaded by unity internally on next launch.
                //So if silent update CDN bundle just do UpdateCatalogs only.
                AsyncOperationHandle<List<IResourceLocator>> updateHandle = Addressables.UpdateCatalogs(catalogsToUpdate, false);
                List<IResourceLocator> updatedLocators = await updateHandle.Task;
                Addressables.Release(updateHandle);
            
                List<object> keysInCatalogUpdate = new List<object>();
                foreach (IResourceLocator locator in updatedLocators)
                    keysInCatalogUpdate.AddRange(locator.Keys);
                GlobalLogger.Debug(RuleName, "[CDN Addressables] Catalog update Handle released...."+ "keysDownloaded count = " + keysInCatalogUpdate.Count);

                //get size of downloaded category
                AsyncOperationHandle<long> innersizeHandle = Addressables.GetDownloadSizeAsync(keysInCatalogUpdate);
                long bytesToDownload = await innersizeHandle.Task;
                float mb = bytesToDownload / BYTES_IN_MB;
                mb = Mathf.Ceil(mb);
                GlobalLogger.Info(RuleName, "[CDN Addressables] About To Download：{bytesToDownload} bytes (~{mb:F2} MB), waiting user confirm",bytesToDownload,mb);
                
                //unload previous bundles
                //todo: please keep below block commented if we restart every time after downloading new bundle.
                //As it's restarting client exe, no need to unload any cache, next launch unity will load the new bundles.
                /*Resources.UnloadUnusedAssets();
                foreach(AssetBundle ab in AssetBundle.GetAllLoadedAssetBundles())
                    ab.Unload(false);
                foreach (object key in keysToDownload)
                {
                    Addressables.ClearDependencyCacheAsync(key);
                }*/
                
                ContentManagerServiceOnCDNUpdateDetected(keysInCatalogUpdate, mb, forceUpdate);
                
                GlobalLogger.Info(RuleName, "[CDN Addressables] Catalog fetched successfully.");
                checkHandle.Release();
                return true;
            }
            else
            {
                GlobalLogger.Info(RuleName, "[CDN Addressables] No catalog updates found.");
                checkHandle.Release();
                return false;
            }
        }

        private async void DownloadAndUpdateCDNCatalogs(List<object> keysToUpdate)
        {
            if (keysToUpdate == null || keysToUpdate.Count == 0)
            {
                GlobalLogger.Debug(RuleName, "[CDN Addressables] No Keys to Download Or Update.");
                return;
            }
            
            OnNewCDNDownload?.Invoke();
            
            foreach (object key in keysToUpdate)
            {
                if (key is string)
                {
                    GlobalLogger.Debug(RuleName, "[CDN Addressables] About to download key: " + key);
                }
            }
            
            //Download bundle
            AsyncOperationHandle loadHandle = Addressables.DownloadDependenciesAsync(keysToUpdate, Addressables.MergeMode.Union, false);
            long bytesTotal = loadHandle.GetDownloadStatus().TotalBytes;
            float totalMb = bytesTotal / BYTES_IN_MB;
            while (!loadHandle.IsDone)
            {
                long bytesDone = loadHandle.GetDownloadStatus().DownloadedBytes;
                float mb = bytesDone / BYTES_IN_MB;
                OnCDNDownloadProgressed?.Invoke(mb, totalMb);
                await Task.Delay(100);
            }
            await loadHandle.Task;
            
            Addressables.Release(loadHandle);
            GlobalLogger.Info(RuleName, "[CDN Addressables] All update bundles downloaded! total download: "+ totalMb + "Mb.");
            OnCDNDownloadCompleted?.Invoke();
            UnityApplicationEventService.RestartGame();
        }

        //Trigger reload from Auth Setup
        public void TriggerReload()
        {
            IsOnForceDownloadFlow = false;
            GameFlowService.ClearAllLocks();
            LoadFallbackSetup(GameModeMultiplayerFallbackSetup.Authentication);
        }
        
        /// <summary>
        /// check if fetching new cdn catalog is needed on each SyncHomeWithData, if needed, handle the checking and reloading
        /// </summary>
        /// <param name="syncData">SyncHomeWithData's data</param>
        /// <returns>returns boolean if reload is being handled</returns>
        public async void OnSyncHomeWithData(SyncData syncData)
        {
            if ((syncData.CatalogUpdated))
            {
                GlobalLogger.Info(RuleName, "SyncHome Command callback has CDN update available as {syncData.CatalogUpdated}", syncData.CatalogUpdated);

                await CheckForAddressablesUpdate(true);   
            }
            else
            {
                GlobalLogger.Info(RuleName, "SyncHome Command callback has found No CDN update available.");
            }
        }
        
        
        /// <summary>
        /// Gets the local Addressables catalog.hash in use
        /// </summary>
        public static async Task<string> GetLocalCatalogHash()
        {
            string persistentPath = Path.Combine(UnityEngine.Application.persistentDataPath, "com.unity.addressables");
            
            if (Directory.Exists(persistentPath))
            {
                string[] hashFiles = Directory.GetFiles(persistentPath, "catalog_*.hash");
                if (hashFiles.Length > 0)
                {
                    string latestHashFile = null;
                    DateTime latestWrite = DateTime.MinValue;

                    foreach (string file in hashFiles)
                    {
                        DateTime writeTime = File.GetLastWriteTimeUtc(file);
                        if (writeTime > latestWrite)
                        {
                            latestWrite = writeTime;
                            latestHashFile = file;
                        }
                    }

                    if (!string.IsNullOrEmpty(latestHashFile))
                    {
                        return await File.ReadAllTextAsync(latestHashFile);
                    }
                }
            }

            //if not in persistent path
            string[] streamingHashFiles = Directory.GetFiles(UnityEngine.Application.streamingAssetsPath, "catalog_*.hash", SearchOption.AllDirectories);
            if (streamingHashFiles.Length > 0)
            {
                return await File.ReadAllTextAsync(streamingHashFiles[0]);
            }
            
            return null;
        }
        
        public override void Unload()
        {
            base.Unload();
            IsOnForceDownloadFlow = false;
        }
    }
}