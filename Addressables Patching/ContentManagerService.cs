using Zero.Setting;
using Bolt.Logging.Core;
using CthulhuTools.Encryption;
using Kodama.GameCore;
using Kodama.GameCore.Content;
using LiveContent.Common;
using LiveContent.Unity;
using LiveContent.Helpers;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using Zero.Content;
using Zero.Data.DynamicConfig.Model;
using Zero.GameClient.LiveContent;
using Zero.GameClient.Services.ServiceDelegates;
using Zero.Model;
using UnityApplication = UnityEngine.Application;

namespace Zero.Services.LiveContent
{
    [ServiceProvider(
        typeof(IContentReaderService),
        typeof(IViewContentReaderService),
        typeof(IRawContentReaderService),
        typeof(ILiveContentEvents),
        typeof(IContentDebugService))]
    public class ContentManagerService :
        GameRule,
        IContentReaderService,
        IViewContentReaderService,
        IRawContentReaderService,
        ILiveContentEvents,
        IContentDebugService
    {

        public static string HIGH_DEFINITION_SUFFIX = "_hd";
        public static string MOBILE_DEFINITION_SUFFIX = "_md";

        private const string CONSOLE_TAG = "ContentManagerService";

        public event Action<ContentUpdatePhase> UpdatePhaseChanged;
        public event Action<int, ContentUpdatePhase> UpdateProgressed;
        public event Action<string> UpdateFailed;
        public event Action ContentReady;
        public event Action<DynamicConfig> OnDynamicConfigUpdate;
        public event Action<int, long, ContentUpdatePhase> InstallProgressed;
        
        public event Action<float, float> CDNDownloadProgressed;

        /// <summary>IContentReaderService, Callback for when a content is modified</summary>
        public event Action OnContentModified;

        [ServiceDependency] internal CDNDownloadService CdnDownloadService;
        [ServiceDependency] internal CthulhuServices.GetDynamicConfig GetDynamicConfig;

        private bool m_ContentAvailable;

        private LiveContentService m_LiveContent;

        private HashSet<string> m_LoadedUnlimitedViews = new HashSet<string>();
        private HashSet<string> m_LoadedGameModeViews = new HashSet<string>();

        public override void Initialize()
        {
            m_ContentAvailable = false;

            SetArgsForLaunch();
            
            CthulhuSetting settings = CthulhuSetting.Load();

            byte[] encryptKey = null;
            string encryptPassPhrase = settings.ContentPassPhrase;
            if (!string.IsNullOrWhiteSpace(encryptPassPhrase))
            {
                int iteration = settings.ContentIteration > 0 ? settings.ContentIteration : 1;
                encryptKey = EncryptionManager.DeriveKey(encryptPassPhrase, iteration);
            }
            // else empty key meaning no encryption

            CdnDownloadService.OnNewCDNDownload += CleanViews;
            m_LiveContent = new LiveContentService();
            m_LiveContent.CheckContentSettingsType = UnityApplication.isEditor;

            List<JsonConverter> converters = new List<JsonConverter>() {
                new ColorConverter(),
                new AnimationCurveConverter(),
                new Vector2Converter(),
                new Vector3Converter(),
                new GradientConverter()
            };

            string contentPath = Path.Combine(UnityApplication.persistentDataPath, "Content");

            m_LiveContent.Initialize(
                contentPath, 
                "LiveContent",
                UnityApplication.streamingAssetsPath, 
                encryptKey,
                false,  
                converters
            );

            m_LiveContent.ContentUpdatePhaseChanged += OnContentUpdatePhaseChanged;
            m_LiveContent.ContentUpdateProgressed += OnContentUpdateProgressed;
            m_LiveContent.ContentUpdateFailed += OnContentUpdateFailed;
            m_LiveContent.ContentInstallProgressed += OnContentInstallProgressed;
            m_LiveContent.OnCDNDownloadProgressed += OnCDNDownloadProgressed;
            
            MarkInitialized();
        }
        
        private void CleanViews()
        {
            GlobalLogger.Debug(RuleName, "Clean previously loaded CDN viewDescriptors -- Complete");
            ((IViewContentReaderService)this).UnloadViews();
            m_LiveContent.Reset();
        }

        private void SetArgsForLaunch()
        {
            Dictionary<string,string> arguments = GetArgs();
            foreach (KeyValuePair<string,string> argument in arguments)
            {
                GlobalLogger.Debug(RuleName, argument.Key + " -|- " + argument.Value);
            }

            if (arguments.ContainsKey("serverRedirectionURL"))
            {
                string serverUrl = arguments["serverRedirectionURL"];
                GlobalLogger.Debug(RuleName, serverUrl);
                CthulhuSetting.SetServerURL(serverUrl);
                GlobalLogger.Debug(RuleName, "serverRedirectionURL is set {serverUrl} ", serverUrl);
            }
        }
        
        private Dictionary<string, string> GetArgs()
        {
            Dictionary<string, string> options = new Dictionary<string, string>();
            string[] args = System.Environment.GetCommandLineArgs();

            // Skipping arg[0] because that's just the name of the exe
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i].Contains("="))
                {
                    string[] arg = args[i].TrimStart('-').Split('=');
                    options[arg[0]] = arg[1];
                }
                else if ((i + 1 < args.Length) && (args[i + 1].StartsWith("-") == false))
                {
                    options[args[i].TrimStart('-')] = args[i + 1];
                    i++;
                }
                else
                {
                    options[args[i].TrimStart('-')] = "";
                }
            }
            return options;
        }


        public override void Unload()
        {
            m_LiveContent.ContentUpdatePhaseChanged -= OnContentUpdatePhaseChanged;
            m_LiveContent.ContentUpdateProgressed -= OnContentUpdateProgressed;
            m_LiveContent.ContentUpdateFailed -= OnContentUpdateFailed;
            m_LiveContent.ContentInstallProgressed -= OnContentInstallProgressed;
            m_LiveContent.OnCDNDownloadProgressed -= OnCDNDownloadProgressed;

            m_LiveContent.Unload();
        }

        #region ContentManagerServices

        /// <summary>
        /// You must call this method before calling 'UpdateContentsAsync'
        /// </summary>
        /// <param name="cdnUrl">Url of the CDN</param>
        /// <param name="manifestName">Name of the manifest file</param>
        [ServiceProvider(typeof(ContentManagerServices.SetConnectionInfos))]
        void SetConnectionInfos(string cdnUrl, string manifestName)
        {
            m_LiveContent.SetConnectionInfos(cdnUrl, manifestName);
        }

        /// <summary>
        /// Updates the contents (must call SetConnectionInfos at least once before)
        /// </summary>
        /// <returns>Operation success</returns>
        [ServiceProvider(typeof(ContentManagerServices.UpdateContentsAsync))]
        async Task<ContentUpdateResult> UpdateContentsAsync()
        {
            return await m_LiveContent.UpdateContentsAsync();
        }

        /// <summary>
        /// Install the contents in case of embedded content
        /// </summary>
        /// <returns>Operation success</returns>
        [ServiceProvider(typeof(ContentManagerServices.InstallContentsAsync))]
        async Task<ContentInstallResult> InstallContentsAsync()
        {
            return await m_LiveContent.InstallContentsAsync();
        }

        /// <summary>
        /// Is content installation needed
        /// </summary>=
        [ServiceProvider(typeof(ContentManagerServices.IsContentInstallRequired))]
        bool IsContentInstallRequired()
        {
            return m_LiveContent.IsContentInstallRequired();
        }

        /// <summary>
        /// Get total size to download
        /// </summary>
        [ServiceProvider(typeof(ContentManagerServices.GetContentInstallSize))]
        private long GetContentInstallSize()
        {
            return m_LiveContent.GetContentInstallSize();
        }

        /// <summary>
        /// Get current content version
        /// </summary>
        /// <returns>Current content version</returns>
        [ServiceProvider(typeof(ContentManagerServices.GetContentVersion))]
        public string GetContentVersion()
        {
            return m_LiveContent.ContentVersion;
        }

        /// <summary>
        /// Prepare the contents
        /// </summary>
        /// <returns>Operation success</returns>
        [ServiceProvider(typeof(ContentManagerServices.PrepareContentsAsync))]
        async Task PrepareContentsAsync()
        {
            m_LiveContent.PrepareContents();
            await m_LiveContent.LoadShadersAsync();
            
            //todo: If we force check CDN bundle catalog update at every launch, and update WITH consent. Uncomment below two lines of code. This shows a popup with ok button.
            //check for CDN update, if CDN update available will halt the game from current loading and force reload from auth step after the download.
            //that is, content ready event will not be invoked this time.
            /*bool isCDNUpdateAvailable = await CdnDownloadService.CheckForAddressablesUpdate(true);
            if (isCDNUpdateAvailable) return;*/
            
            //todo: If we force check CDN bundle catalog update at every launch, and update WITHOUT consent. This below block does it and update progress in the loading bar.
            if (m_LiveContent.AddressableCatalogsToUpdate.Count != 0)
            {
                try
                {
                    await CdnDownloadService.PreDownloadStartupKeys(m_LiveContent.AddressableCatalogsToUpdate);
                }
                catch
                {
                    GlobalLogger.Error("[CDN]", "PreDownloadStartupKeys has error, skipping it and marking ContentReady");
                }
            }
            
            m_ContentAvailable = true;
            ContentReady?.Invoke();
        }

        /// <summary>
        /// Processes a dynamic content update by invoking the dynamic config callback.
        /// </summary>
        [ServiceProvider(typeof(ContentManagerServices.ProcessDynamicContentUpdate))]
        public void ProcessDynamicContentUpdate()
        {
            GetDynamicConfig?.Invoke((dynamicConfig) =>
            {
                if (dynamicConfig != null)
                {
                    OnDynamicConfigUpdate?.Invoke(dynamicConfig);
                }
            });
        }

        #endregion

        #region ContentServices

        /// <summary>
        /// Return the name of the content from its numeric ID.
        /// </summary>
        /// <param name="contentId">Numeric ID of the content</param>
        /// <returns>The name of the content, ot an empty string if the cotnent does not exists.</returns>
        [ServiceProvider(typeof(ContentServices.GetContentName))]
        string GetContentName(ulong contentId)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.GetContentName(contentId);
        }

        /// <summary>
        /// Return the numeric ID of the content from its name.
        /// Return 0 if the content does not exist.
        /// </summary>
        [ServiceProvider(typeof(ContentServices.GetContentId))]
        ulong GetContentId(string contentName)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.GetContentId(contentName);
        }

        /// <summary>
        /// Return the name of the local manifest.
        /// </summary>
        /// <returns>The name of the local manifest.</returns>
        [ServiceProvider(typeof(ContentServices.GetLocalManifestName))]
        string GetLocalManifestName()
        {
            return m_LiveContent.LocalManifestName;
        }

        #endregion

        #region IRawContentReaderService

        /// <summary>
        /// Try to read a raw content data, bypassing all caches and post processes. This always use the CthulhuSerializer.
        /// This is low level stuff, use IContentReaderService if you only want to get a content.
        /// ONLY USE THIS IF YOU REALLY KNOW WHAT YOU'RE DOING.
        /// </summary>
        /// <param name="fileName">Name of the file to read.</param>
        /// <param name="logErrorIfNotFound">Will print an error if the content does not exists.</param>
        /// <returns>The content, or null if the content does not exists.</returns>
        T IRawContentReaderService.RawReadContent<T>(string fileName, bool logErrorIfNotFound)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.LoadData<T>(fileName, logErrorIfNotFound, BaseLiveContentService.SerializationFlow.CthulhuSerializer);
        }

        /// <summary>
        /// Open a read stream to the specified content file.
        /// ONLY USE THIS IF YOU REALLY KNOW WHAT YOU'RE DOING.
        /// </summary>
        /// <param name="fileName">Name of the file to open.</param>
        /// <returns>Read only stream</returns>
        Stream IRawContentReaderService.OpenRead(string fileName)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.OpenRead(fileName);
        }

        /// <summary>
        /// Return the path of the downloaded live content
        /// </summary>
        string IRawContentReaderService.GetContentPath()
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.ContentPath;
        }

        /// <summary>
        /// Get the file name of the content.
        /// </summary>
        string IRawContentReaderService.GetFileName(string name)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.GetFileName(name);
        }

        #endregion

        #region IContentReaderService

        /// <summary>
        /// Get all LiveOpsContent names listed in a collection.
        /// </summary>
        /// <param name="collectionName">Name of the collection (same as the ID specified in the LiveOpsContentAttribute)</param>
        /// <returns></returns>
        IEnumerable<string> IContentReaderService.LoadContentNames(string collectionName)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.LoadContentNames(collectionName);
        }

        /// <summary>
        /// Load all LiveOpsContent listed in a collection.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <param name="collectionName">Name of the collection (same as the ID specified in the LiveOpsContentAttribute)</param>
        /// <returns></returns>
        IEnumerable<T> IContentReaderService.LoadContents<T>(string collectionName)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.LoadContents<T>(collectionName);
        }

        /// <summary>
        /// Return true if the content reader is ready.
        /// </summary>
        bool IContentReaderService.IsContentReady()
        {
            return m_ContentAvailable && m_LiveContent.IsContentReady();
        }

        /// <summary>
        /// Get a content by content name.
        /// </summary>
        T IContentReaderService.GetContent<T>(string contentId)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.LoadContent<T>(contentId, false);
        }

        /// <summary>
        /// Get a content by content ID.
        /// </summary>
        T IContentReaderService.GetContent<T>(ulong contentId)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.LoadContent<T>(contentId, false);
        }

        #endregion

        #region IViewContentReaderService

        /// <summary>
        /// Get all LiveOpsView names for the type parameter
        /// </summary>
        /// <param name="viewType">The type of the ViewDescriptor</param>
        /// <returns></returns>
        IEnumerable<string> IViewContentReaderService.LoadViewNames(Type viewType)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return m_LiveContent.LoadViewNames(viewType);
        }

        /// <summary>
        /// Synchronously load all views and all of their assets
        /// </summary>
        IEnumerable<T> IViewContentReaderService.LoadViews<T>(AssetLifetime lifetime, RenderQualityFeature renderQualtityFeature, bool forceHD, bool skipUnload)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            IEnumerable<string> viewNames = m_LiveContent.LoadViewNames(typeof(T));
            List<T> views = new List<T>();
            foreach (string viewID in viewNames)
            {
                if (!viewID.EndsWith(HIGH_DEFINITION_SUFFIX) &&
                    !viewID.EndsWith(MOBILE_DEFINITION_SUFFIX))
                {
                    T view = this.LoadView<T>(viewID, lifetime, renderQualtityFeature, forceHD, skipUnload);
                    if (view != null)
                    {
                        views.Add(view);
                    }
                }
            }
            return views;
        }

        /// <summary>
        /// Synchronously load a view and all of its assets
        /// </summary>
        /// <typeparam name="T">Type of the View</typeparam>
        /// <param name="viewID">ID of the View</param>
        /// <returns>Constructed View</returns>
        T IViewContentReaderService.LoadView<T>(string viewID, AssetLifetime lifetime, RenderQualityFeature renderQualtityFeature, bool forceHD, bool skipUnload)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            return this.LoadView<T>(viewID, lifetime, renderQualtityFeature, forceHD, skipUnload);
        }

        /// <summary>
        /// Unreference the view from the content manager (and all of its dependent assets)
        /// </summary>
        /// <param name="viewID"></param>
        void IViewContentReaderService.UnloadView(string viewID)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            m_LiveContent.UnloadView(viewID);
            m_LoadedGameModeViews.Remove(viewID);
            m_LoadedUnlimitedViews.Remove(viewID);
        }

        /// <summary>
        /// Unload all bundles
        /// </summary>
        void IViewContentReaderService.UnloadViews()
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            m_LiveContent.UnloadBundles();
            m_LoadedGameModeViews.Clear();
            m_LoadedUnlimitedViews.Clear();
        }

        /// <summary>
        /// Check if a view exist
        /// </summary>
        bool IViewContentReaderService.ViewExist(string viewName)
        {
            return m_ContentAvailable && m_LiveContent.ViewExists(viewName);
        }

        /// <summary>
        /// Unload all the view linked to the game mode.
        /// </summary>
        void IViewContentReaderService.UnloadGameModeViews()
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            foreach (string viewId in m_LoadedGameModeViews)
            {
                m_LiveContent.UnloadView(viewId);
            }
            m_LoadedGameModeViews.Clear();
        }

        #endregion

        #region IContentDebugService

        /// <summary>
        /// Get the underlying live content service.
        /// FOR DEBUG PURPOSE ONLY.
        /// </summary>
        LiveContentService IContentDebugService.LiveContent => m_LiveContent;

        /// <summary>
        /// Try to retrieve LiveOpsContent names for the type parameter (implies a ForceLoad on this type).
        /// Should be restricted to edition and debug purpose
        /// </summary>
        /// <param name="type">The type of the ContentSettings</param>
        /// <returns></returns>
        IEnumerable<string> IContentDebugService.LoadContentNames(System.Type type)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            ForceLoadContents(type);
            return m_LiveContent.GetLoadedContentNames(type);
        }

        /// <summary>
        /// Try get content with a content id. Returns true if content was found.
        /// </summary>
        /// <param name="contentIdWithoutPrefix">The content id without prefix.</param>
        /// <param name="objectType">The type of the content.</param>
        /// <param name="foundObject">The content as an object.</param>
        /// <returns>Returns true if content was found.</returns>
        bool IContentDebugService.TryGetContentWithoutPrefix(string contentIdWithoutPrefix, System.Type objectType, out object content)
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            ForceLoadContents(objectType);
            content = m_LiveContent.LoadContent(contentIdWithoutPrefix, objectType);
            return content != null;
        }

        /// <summary>
        /// Notify whenever a content was modified.
        /// </summary>
        void IContentDebugService.NotifyContentModified()
        {
            if (!m_ContentAvailable)
            {
                HandleInvalidContentAccess();
            }
            OnContentModified?.Invoke();
        }

        #endregion

        /// <summary>
        /// Synchronously load a view and all of its assets
        /// </summary>
        private T LoadView<T>(string viewID, AssetLifetime lifetime, RenderQualityFeature renderQualtityFeature, bool forceHD, bool skipUnload) where T : ViewDescriptor, new()
        {
            GlobalLogger.Assert(!string.IsNullOrEmpty(viewID), CONSOLE_TAG, "View ID {viewID} is invalid.", viewID);

            /*
            T view;
            if (forceHD || GetRenderQuality(renderQualtityFeature) == RenderQualityDefinition.HighDefinition)
            {
                view = m_LiveContent.TryLoadViewVariant<T>(viewID, GraphicsSettingsService.HIGH_DEFINITION_SUFFIX);
            }
            else
            {
                view = m_LiveContent.LoadView<T>(viewID, skipUnload);
            }
            */

            T view = m_LiveContent.LoadView<T>(viewID, skipUnload);
            if (view != null)
            {
                viewID = view.ViewId;
                if (lifetime == AssetLifetime.GameMode)
                {
                    if (!m_LoadedUnlimitedViews.Contains(viewID))
                    {
                        m_LoadedGameModeViews.Add(viewID);
                    }
                    else
                    {
                        GlobalLogger.Info("ContentManagerService", "You wanted to load {ViewID} for GameMode only but was already registred as Unlimited", viewID);
                    }
                }
                else // AssetLifetime.Unlimited
                {
                    if (m_LoadedGameModeViews.Contains(viewID))
                    {
                        m_LoadedGameModeViews.Remove(viewID);
                        GlobalLogger.Warning("ContentManagerService", "You reload {ViewID} as Unlimited", viewID);

                    }
                    m_LoadedUnlimitedViews.Add(viewID);
                }
            }

            return view;
        }

        private void ForceLoadContents(System.Type type)
        {
            LiveContentClassAttribute attribute = type.GetCustomAttribute<LiveContentClassAttribute>();
            if (attribute != null)
            {
                m_LiveContent.LoadContentsDebug(attribute.Identifier, type);
            }
        }

        private void OnContentUpdatePhaseChanged(ContentUpdatePhase phase)
        {
            UpdatePhaseChanged?.Invoke(phase);
        }

        private void OnContentUpdateProgressed(int progress, ContentUpdatePhase phase)
        {
            UpdateProgressed?.Invoke(progress, phase);
        }

        private void OnContentUpdateFailed(string error)
        {
            UpdateFailed?.Invoke(error);
        }
        
        private void OnContentInstallProgressed(int progress, long installSize, ContentUpdatePhase phase)
        {
            InstallProgressed?.Invoke(progress, installSize, phase);
        }
        
        private void OnCDNDownloadProgressed(float currentMb, float totalMb)
        {
            CDNDownloadProgressed?.Invoke(currentMb, currentMb);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private void HandleInvalidContentAccess()
        {
            GlobalLogger.Error(RuleName, "Invalid live content access. Live content is not yet available.");
        }
    }
}
