// ************************************************************************
// File Name:   LimitedInventoryService.cs
// Purpose:     Service for Limited Inventory Items Cache
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2024 Ubisoft Abu Dhabi
// ************************************************************************

using Bolt.Logging.Core;
using Kodama.GameCore;
using Zero.Data;
using Zero.GameClient.Services.ServiceDelegates;
using Zero.Model;
using System;
using System.Collections.Generic;
using Zero.Data.InventoryItems;

//todo: player limited inventory is not in the same scope as other player data. Later we will need to add this cache to DataManagerService instead of feature specific cache.
namespace Zero.Services
{
    [ServiceProvider(typeof(LimitedInventoryService))]
    public class LimitedInventoryService : ClientGameRule
    {
        [ServiceDependency]
        internal CthulhuServices.SyncLimitedInventory SyncLimitedInventory;
        [ServiceDependency]
        internal FlowEventServices.RegisterFlowEvent RegisterFlowEvent;
        [ServiceDependency]
        internal CthulhuServices.GetPlayerInventory GetPlayerInventory;

        private PlayerLimitedInventory m_CachedLimitedInventory;
        
        public Action OnPlayerLimitedInventorySynced;
        public bool IsCacheInitialized = false;
        
        public override void Initialize()
        {
            RegisterFlowEvent(ZeroFlowEvent.AuthenticationSucceeded, OnAuthenticationSucceeded);
            m_CachedLimitedInventory = new PlayerLimitedInventory();
            GlobalLogger.Info("LimitedInventoryService", "m_CachedLimitedInventory is initialized with default");
            MarkInitialized();
        }

        private void OnAuthenticationSucceeded(ZeroFlowEvent ev, object payload)
        {
            SyncLimitedInventory((limitedInventory) =>
            {
                m_CachedLimitedInventory = limitedInventory;
                GlobalLogger.Info("LimitedInventoryService", 
                    "Got callback of SyncLimitedInventory, m_CachedLimitedInventory is assigned with the result, result has {limitedInventory?.Inventory?.Count} items", 
                    limitedInventory?.Inventory?.Count);
                IsCacheInitialized = true;
                OnPlayerLimitedInventorySynced?.Invoke();
            });
        }

        public PlayerLimitedInventory GetPlayerLimitedInventory()
        {
            //reflect player inventory limited items change, *limitation: no new items can be added during same session, as the limited inventory only initialize once at auth.
            List<string> currentLimitedItemIds = GetPlayerInventory().LimitedItemIds;
            Dictionary<string, InventoryItem> newlyBlockedInventoryItems = new Dictionary<string, InventoryItem>();
            Dictionary<string, InventoryItem> newlyRestoredInventoryItems = new Dictionary<string, InventoryItem>();
            foreach (KeyValuePair<string, InventoryItem> itemEntry in m_CachedLimitedInventory.Inventory)
            {
                if(!currentLimitedItemIds.Contains(itemEntry.Key)) newlyBlockedInventoryItems.Add(itemEntry.Key, itemEntry.Value);
            }
            foreach (KeyValuePair<string, InventoryItem> blockedItemEntry in m_CachedLimitedInventory.BlockedInventory)
            {
                if(currentLimitedItemIds.Contains(blockedItemEntry.Key)) newlyRestoredInventoryItems.Add(blockedItemEntry.Key, blockedItemEntry.Value);
            }
            foreach (KeyValuePair<string, InventoryItem> toRemoveItemEntry in newlyBlockedInventoryItems)
            {
                m_CachedLimitedInventory.Inventory.Remove(toRemoveItemEntry.Key);
                m_CachedLimitedInventory.BlockedInventory.Add(toRemoveItemEntry.Key, toRemoveItemEntry.Value);
            }
            foreach (KeyValuePair<string, InventoryItem> toRestoreItemEntry in newlyRestoredInventoryItems)
            {
                m_CachedLimitedInventory.Inventory.Add(toRestoreItemEntry.Key, toRestoreItemEntry.Value);
                m_CachedLimitedInventory.BlockedInventory.Remove(toRestoreItemEntry.Key);
            }
            
            return m_CachedLimitedInventory;
        }
        
        public bool IsItemNFT(InventoryItem item)
        {
            if (!IsCacheInitialized)
                return false;
            
            return GetPlayerLimitedInventory().Inventory.ContainsKey(item.Id);
        }
    }
}