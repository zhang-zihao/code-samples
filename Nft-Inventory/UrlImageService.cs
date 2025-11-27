// ************************************************************************
// File Name:   UrlImageService.cs
// Purpose:     Service for Getting Remote Sprite for Limited Inventory Items
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2024 Ubisoft Abu Dhabi
// ************************************************************************
using System;
using Kodama.GameCore;
using UnityEngine;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bolt.Logging.Core;
using UnityEngine.Networking;

namespace Zero.Services
{
    [ServiceProvider(typeof(UrlImageService))]
    public class UrlImageService: ClientGameRule
    {
        private Dictionary<string,Texture2D> m_urlTextureDict = new Dictionary<string, Texture2D>();
        
        public override void Initialize()
        {
            MarkInitialized();
        }

        public override void Unload()
        {
            MarkUnloaded();
        }

        /// <summary>
        /// Get Remote 
        /// </summary>
        /// <param name="url">image url</param>
        /// <param name="onDownload">callback on game download</param>
        public async void GetRemoteSpriteWithCallback(string url, Action<Sprite> onDownload)
        {
            Sprite sprite = await GetRemoteSprite(url);
            onDownload?.Invoke(sprite);
        }
        
        public async Task<Sprite> GetRemoteSprite(string url, bool cache = true)
        {
            if (string.IsNullOrEmpty(url))
                return null;
            
            //if exists in cache just return it
            if (m_urlTextureDict.ContainsKey(url))
            {
                //todo change this to use raw image, so we can skip the sprite convert
                Texture2D texture2D = m_urlTextureDict[url];
                if (texture2D != null)
                {
                    return Sprite.Create(texture2D, new Rect(0, 0, texture2D.width, texture2D.height), new Vector2(0.5f, 0.5f));
                }
            }

            using (UnityWebRequest www = UnityWebRequestTexture.GetTexture(url))
            {
                var asyncOp = www.SendWebRequest();
                while (asyncOp.isDone == false)
                    await Task.Delay(1000 / 30); //30 hertz

                if (www.result != UnityWebRequest.Result.Success)
                {
                    GlobalLogger.Error("NotificationBannerService", "Error: {www.error}, URL:{www.url}", www.error, www.url);
                    return null;
                }
                else
                {
                    //get texture from web
                    Texture2D downloadedTexture = DownloadHandlerTexture.GetContent(www);
                    
                    //add to cache
                    if (cache)
                        m_urlTextureDict[url] = downloadedTexture;
                    return Sprite.Create(downloadedTexture, new Rect(0, 0, downloadedTexture.width, downloadedTexture.height), new Vector2(0.5f, 0.5f));
                }
            }
        }
    }
    
}