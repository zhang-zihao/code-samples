using Bolt.Logging.Core;
using CthulhuTools.Content.Model;
using LiveContent.Common;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using Zero.Content;
using Zero.GameClient.LiveContent;
using System.Collections.Concurrent;
using Zero.Util;
using Frameworks.LiveContent;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace LiveContent.Unity
{
    public class LiveContentService : BaseLiveContentService
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        public Action<string> OnViewLoaded;
#endif

        private struct ViewHandler
        {
            public ViewDescriptor View;
            public AsyncOperationHandle<ViewDescriptor> Handler;
        }

        private ViewDescriptorCollectionDatabase m_ViewDescriptorCollectionDatabase;

        public string StreamingContentPath { get; private set; }
        public string StreamingAssetsPath { get; private set; }
        public List<string> AddressableCatalogsToUpdate = new List<string>();

        private HashSet<string> m_CollectionsWithError;
        private List<ContentTypeInfo> m_ContentTypeInfos;
        private bool m_IsDebugEnabled;

        private IDictionary<string, IEnumerable<ViewDescriptor>> m_LoadedViewCollections;
        private IDictionary<string, ViewHandler> m_LoadedViews;
        private bool m_DidLoadShaders = false;

        private JsonSerializerSettings m_ViewSerializer;
        private ConcurrentDictionary<string, byte> m_LocalCDNFiles = null;

        private const string CONSOLE_TAG = "LiveContentService";
        private const string SHADER_BUNDLE_NAME = "ab_shader_bundle";
        private const string WARMUP_VARIANT_COLLECTION_LOAD_BASE = "ZeroVariants_";
#if UNITY_EDITOR
        private const string LAST_UPDATE_SKIPPED_VIEWS_KEY = "WC_LAST_UPDATE_SKIPPED_VIEWS";
#endif

        public const string ShaderCompilationTimeKey = "DeviceShaderCompilationTime";

        private LiveContentFileHelper m_LiveContentFileHelper;
        private List<AssetBundle> m_ToUnloadSkippedBundles;
        private LiveContentInstaller m_Installer;

        public event Action<float, float> OnCDNDownloadProgressed;

        public async void Initialize(string contentPath, string streamingContentPath, string streamingAssetsPath, byte[] encryptKey, bool useLightweightUpdate,
            List<JsonConverter> additionalConverters)
        {
            //check the addressables catalog update
            GlobalLogger.Debug("CDN:", "[CDN Addressables] Checking for catalog updates...");
            AsyncOperationHandle<List<string>> checkHandle = Addressables.CheckForCatalogUpdates(false);
            await checkHandle.Task;
            GlobalLogger.Debug("CDN:", "[CDN Addressables] Check catalog updates task complete...");
            
            List<string> catalogsToUpdate = new List<string>();
            if (checkHandle.Result != null)
            {
                foreach (string catalog in checkHandle.Result)
                {
                    catalogsToUpdate.Add(catalog);
                }
            }

            AddressableCatalogsToUpdate = catalogsToUpdate;
            
            //addressables catalog update must be before this BetterStreamingAssets initialize, or it will be init from BetterStreamingAssets silently.
            BetterStreamingAssets.Initialize();

            StreamingContentPath = streamingContentPath;
            StreamingAssetsPath = streamingAssetsPath;

            m_CollectionsWithError = new HashSet<string>();
            m_ContentTypeInfos = new List<ContentTypeInfo>();
            m_IsDebugEnabled = false;

            m_LoadedViews = new Dictionary<string, ViewHandler>();
            m_LoadedViewCollections = new Dictionary<string, IEnumerable<ViewDescriptor>>();
            m_ToUnloadSkippedBundles = new List<AssetBundle>();

            // TODO Still used ?
            m_ViewSerializer = new JsonSerializerSettings();

            foreach (JsonConverter additionalConverter in additionalConverters)
            {
                m_ViewSerializer.Converters.Add(additionalConverter);
            }

            m_LiveContentFileHelper = new LiveContentFileHelper();
            m_LiveContentFileHelper.Initialize(contentPath, StreamingContentPath, StreamingAssetsPath);

            m_Installer = new LiveContentInstaller();
            
            base.Initialize(contentPath, encryptKey, useLightweightUpdate);
            
            GlobalLogger.Info("CDN:", "Persistent data path is: " + Application.persistentDataPath);
            
            m_ViewDescriptorCollectionDatabase = Addressables.LoadAssetAsync<ViewDescriptorCollectionDatabase>(ViewDescriptorCollectionDatabase.ADRESS).WaitForCompletion();
            GlobalLogger.Debug("CDN:", "LiveContentService: m_ViewDescriptorCollectionDatabase load done");
            
            if (m_ViewDescriptorCollectionDatabase == null)
            {
                GlobalLogger.Error("CDN:", "m_ViewDescriptorCollectionDatabase is null in live content service initialize");
                Addressables.ClearDependencyCacheAsync("*");
                Caching.ClearCache();
                GlobalLogger.Debug("CDN:", "Clearing addressables caches done. Reinitializing... ");
                AsyncOperationHandle<IResourceLocator> reInitHandle = Addressables.InitializeAsync();
                await reInitHandle.Task;
            
                GlobalLogger.Debug("CDN:", "Addressables.InitializeAsync done., getting m_ViewDescriptorCollectionDatabase again");
            
                m_ViewDescriptorCollectionDatabase = Addressables.LoadAssetAsync<ViewDescriptorCollectionDatabase>(ViewDescriptorCollectionDatabase.ADRESS).WaitForCompletion();
                if (m_ViewDescriptorCollectionDatabase == null)
                {
                    GlobalLogger.Error("CDN:", "second try getting m_ViewDescriptorCollectionDatabase is still returning null in live content service initialize");
                }
            }
            if (m_ViewDescriptorCollectionDatabase.ViewInfos == null)
            {
                GlobalLogger.Error("CDN:", "m_ViewDescriptorCollectionDatabase.ViewInfos is null in live content service initialize");
            }
            if (m_UseLightweightUpdate)
                LoadLocalCDNFileMap();
        }

        protected override ContentVersionManifest LoadManifestFile(string manifestUrl)
        {
            if (m_UseLightweightUpdate)
            {
                byte[] encryptedManifest = File.ReadAllBytes(manifestUrl);
                ContentVersionManifest manifest = m_Serializer.Deserialize<ContentVersionManifest>(encryptedManifest);
                File.WriteAllBytes(LocalManifestPath, encryptedManifest);
                return manifest;
            }
            return base.LoadManifestFile(manifestUrl);
        }

        protected override string GetManifestUrl()
        {
            return m_UseLightweightUpdate ?
                Path.Combine(ContentPath, LocalManifestName) :
                base.GetManifestUrl();
        }

        protected override void DeleteObsoleteFile(string filePath)
        {
            if (!m_UseLightweightUpdate)
                File.Delete(filePath);
        }

        public override void Reset()
        {
            base.Reset();

            Unload();
            m_LoadedViews.Clear();
            m_LoadedViewCollections.Clear();
        }

        protected override BaseLiveContentUpdater GetContentUpdater(Dictionary<string, string> fileMap)
        {
            LiveContentUpdater updater = new LiveContentUpdater();
            updater.Init(m_LocalCDNFiles, fileMap, m_CDNUrl, ContentPath, StreamingContentPath, StreamingAssetsPath, m_UseLightweightUpdate, false, m_LiveContentFileHelper);
            return updater;
        }

        private void InstallerOnInstallProgressChanged(object sender, int e)
        {
            ContentInstallProgressed?.Invoke(Mathf.RoundToInt(e), m_Installer.GetInstallSize(), ContentUpdatePhase.Install);
        }

        protected override IEnumerable<string> GetObsoleteFiles(Dictionary<string, string> oldFilemap)
        {
            IEnumerable<string> obsoleteFiles = base.GetObsoleteFiles(oldFilemap);
            if (m_UseLightweightUpdate)
                obsoleteFiles = obsoleteFiles.Where(x => LiveContentHelper.HasAdditionalFileType(x));

            return obsoleteFiles;
        }

        protected override bool ShouldBeDeleted(string filePath)
        {
#if !UNITY_ANDROID
            if (!File.Exists(filePath)) // Can be in StreamingAssets
            {
                return false;
            }
#endif
            return base.ShouldBeDeleted(filePath);
        }

        protected override void DeleteAdditionalFileIfNeeded(string filePath, string fileName)
        {
            if (!LiveContentHelper.TryGetAdditionalFileType(fileName, out AdditionalFileType type) || type == AdditionalFileType.Zip)
                return;

            if (type == AdditionalFileType.Wwise)
            {
                if (!m_FileNames.ContainsKey(LiveContentHelper.GetManifestWwiseKey(fileName)))
                {
                    string path = Path.Combine(Path.GetDirectoryName(filePath), LiveContentHelper.GetOriginalWwiseFileName(fileName));
                    if (File.Exists(path))
                        File.Delete(path);
                }
            }
            else if (type == AdditionalFileType.Wmd)
            {
                string proxyFilepath = Path.Combine(Path.GetDirectoryName(filePath), DecompressingBinaryHelper.GetWMDRawFileName(fileName));
                if (File.Exists(proxyFilepath))
                    File.Delete(proxyFilepath);
            }
        }

        private void LoadLocalCDNFileMap()
        {
            m_LocalCDNFiles = new ConcurrentDictionary<string, byte>();
            if (m_FileNames != null)
            {
                Dictionary<string, string>.ValueCollection files = m_FileNames.Values;
                if (files != null)
                {
                    foreach (string file in files)
                    {
                        if (LiveContentHelper.HasAdditionalFileType(file))
                            m_LocalCDNFiles.GetOrAdd(file, 1);
                    }
                }
            }
        }

        public new async Task<ContentUpdateResult> UpdateContentsAsync()
        {
            ContentUpdateResult result = await base.UpdateContentsAsync();

            if (result.Success)
            {
#if UNITY_EDITOR
                UnityEditor.EditorPrefs.SetBool(LAST_UPDATE_SKIPPED_VIEWS_KEY, false);
#endif
            }
            
            return result;
        }

        public bool IsContentInstallRequired()
        {
            if (m_UseLightweightUpdate)
            {
                return false;
            }

            // > 1 because manifestName.txt is inside content folder before the install time 
            bool contentFolderFilled = Directory.Exists(ContentPath) && Directory.GetFiles(ContentPath).Length > 1;
            if (!BetterStreamingAssets.DirectoryExists(StreamingContentPath) || contentFolderFilled)
            {
                return false;
            }

            return true;
        }

        public long GetContentInstallSize()
        {
            if (!IsContentInstallRequired())
            {
                return 0;
            }

            return m_Installer.GetInstallSize();
        }

        public async Task<ContentInstallResult> InstallContentsAsync()
        {
            if (!IsContentInstallRequired())
            {
                return new ContentInstallResult(true, true, string.Empty, null);
            }

            ContentUpdatePhaseChanged?.Invoke(ContentUpdatePhase.Install);
            
            m_Installer.Init(StreamingContentPath, StreamingAssetsPath, ContentPath, m_UseLightweightUpdate);
            m_Installer.GetInstallSize();
            m_Installer.InstallProgressChanged += InstallerOnInstallProgressChanged;
            
            ContentInstallResult result = await m_Installer.Run();
            m_Installer.InstallProgressChanged -= InstallerOnInstallProgressChanged;
            
            return result;
        }

        /// <summary>
        /// Load all LiveOpsView names for the type parameter.
        /// </summary>
        public CollectionContent LoadViewNames(Type viewType)
        {
            string collectionName = GetViewCollectionName(viewType);
            if (m_LoadedCollectionNames.ContainsKey(collectionName))
                return m_LoadedCollectionNames[collectionName];

            CollectionContent collection = m_ViewDescriptorCollectionDatabase.FindCollection(collectionName);
            m_LoadedCollectionNames.Add(collectionName, collection);
            return collection;
        }

        public override IEnumerable<T> LoadContents<T>(string collectionName)
        {
            bool useOptimizedLoadContent = !m_IsDebugEnabled;
            if (useOptimizedLoadContent)
            {
                return InnerLoadContents<T>(collectionName);
            }
            else
            {
                return (IEnumerable<T>)LoadContentsDebug(collectionName, typeof(T));
            }
        }

        public static string TrimLiveContentPrefix(string contentName)
        {
            string result = contentName;
            if (result.StartsWith(LiveContentConsts.CONTENT_PREFIX_SEP))
            {
                result = result.Substring(LiveContentConsts.CONTENT_PREFIX_SEP.Length);
            }
            return result;
        }

        public IEnumerable<ContentSettings> LoadContentsDebug(string collectionName, Type type)
        {
            if (!typeof(ContentSettings).IsAssignableFrom(type))
            {
                GlobalLogger.Error(CONSOLE_TAG, "Type {Type} isn't derived from ContentSettings", type.Name);
                return Enumerable.Empty<ContentSettings>();
            }

            if (m_LoadedCollections.ContainsKey(collectionName))
                return m_LoadedCollections[collectionName];

            CollectionContent collection = GetCollectionContent(collectionName);
            if (collection == null)
            {
                if (m_CollectionsWithError != null)
                {
                    if (!m_CollectionsWithError.Contains(collectionName))
                    {
                        m_CollectionsWithError.Add(collectionName);
                    }
                }
                return Enumerable.Empty<ContentSettings>();
            }

            if (m_CollectionsWithError != null)
            {
                m_CollectionsWithError.Remove(collectionName);
            }

            Array contents = Array.CreateInstance(type, collection.Count);

            int i = 0;
            foreach (string contentName in collection)
            {
                object content = LoadContent(contentName, type);
                contents.SetValue(content, i++);
            }

            m_LoadedCollections.Add(collectionName, (IEnumerable<ContentSettings>)contents);

            return m_LoadedCollections[collectionName];
        }

        /// <summary>
        /// Load shaders used by LiveOps materials (this should be call before any LoadView).
        /// </summary>
        /// <returns></returns>
        public Task LoadShadersAsync()
        {
            return Task.CompletedTask;
        }
        
        public bool ViewExists(string viewName)
        {
            if (m_ViewDescriptorCollectionDatabase == null)
            {
                GlobalLogger.Error("CDN:", "m_ViewDescriptorCollectionDatabase is null in live content service ViewExists method");
                GlobalLogger.Error("CDN:", "requested viewName is " + viewName);
            }
            if (m_ViewDescriptorCollectionDatabase.ViewInfos == null)
            {
                GlobalLogger.Error("CDN:", "m_ViewDescriptorCollectionDatabase.ViewInfos is null in live content service ViewExists method");
                GlobalLogger.Error("CDN:", "requested viewName is " + viewName);
            }
            return m_ViewDescriptorCollectionDatabase.ViewInfos.FindIndex(x => x.Name == viewName) > -1;
        }

        public IEnumerable<T> LoadViews<T>() where T : ViewDescriptor, new()
        {
            string collectionName = GetViewCollectionName(typeof(T));

            if (m_LoadedViewCollections.ContainsKey(collectionName))
            {
                return (IEnumerable<T>)m_LoadedViewCollections[collectionName];
            }

            List<string> collection = LoadViewNames(typeof(T));

            if (collection == null)
            {
                return Enumerable.Empty<T>();
            }

            T[] contents = new T[collection.Count];
            int i = 0;
            foreach (string contentName in collection)
            {
                // hack : never pre-load/warm-up HD models
                if (!contentName.EndsWith("_hd"))
                {
                    contents[i] = LoadView<T>(contentName);
                }
                ++i;
            }

            m_LoadedViewCollections.Add(collectionName, contents);
            return contents;
        }

        public T TryLoadViewVariant<T>(string viewID, string nameVariant) where T : ViewDescriptor, new()
        {
            if(ViewExists(GetViewFileName(viewID + nameVariant)))
            {
                return LoadView<T>(viewID + nameVariant);
            }

            return LoadView<T>(viewID);
        }

        /// <summary>
        /// Load a view and all of its assets (don't use Wait() on the main thread since it will block the assets loading)
        /// </summary>
        /// <typeparam name="T">Type of the View</typeparam>
        /// <param name="viewID">ID of the View</param>
        /// <returns>The view</returns>
        public T LoadView<T>(string viewID, bool skipUnload = false) where T : ViewDescriptor, new()
        {
            T viewDescriptor = null;
            if (m_LoadedViews.TryGetValue(viewID, out ViewHandler viewHandler))
            {
                viewDescriptor = (T)viewHandler.View;
                if (viewDescriptor)
                    return viewDescriptor;

                GlobalLogger.Error(CONSOLE_TAG, "Failed to load ViewDescriptor '{ViewID}'.", viewID);
                return null;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (OnViewLoaded != null)
            {
                OnViewLoaded.Invoke(viewID);
            }
#endif
            if (ViewExists(viewID))
            {
                viewHandler.Handler = Addressables.LoadAssetAsync<ViewDescriptor>(viewID);
                viewHandler.Handler.WaitForCompletion();
                viewDescriptor = viewHandler.Handler.Status == AsyncOperationStatus.Succeeded ? (T)viewHandler.Handler.Result : null;
                viewHandler.View = viewDescriptor;
                m_LoadedViews.Add(viewID, viewHandler);
                if (viewDescriptor != null)
                {
                    viewDescriptor.ViewId = viewID;
                }
            }

            if (viewDescriptor == null)
                GlobalLogger.Error(CONSOLE_TAG, "Failed to load ViewDescriptor '{ViewID}'.", viewID);

            return viewDescriptor;
        }

   
        public string GetFileName(string name)
        {
            if (!m_FileNames.TryGetValue(name, out string fileName))
            {
                GlobalLogger.Error(CONSOLE_TAG, "File named '{FileName}' unknown.", name);
                return null;
            }
            return fileName;
        }

        public Stream OpenRead(string name)
        {
            return m_LiveContentFileHelper.GetFileStream(name);
        }

        /// <summary>
        /// Unreference the view from the content manager (and all of its dependent assets)
        /// </summary>
        /// <param name="viewID"></param>
        public void UnloadView(string viewID)
        {
            if (!m_LoadedViews.TryGetValue(viewID, out ViewHandler handler))
            {
                GlobalLogger.Warning(CONSOLE_TAG, "View (id: {ViewID}) was not loaded.", viewID);
                return;
            }

            m_LoadedViews.Remove(viewID);
            Addressables.Release(handler.Handler);
        }

        public override void Unload()
        {
            ICollection<string> viewIds = m_LoadedViews.Keys;
            for (int i = viewIds.Count - 1; i >= 0; i--)
            {
                UnloadView(viewIds.ElementAt(i));
            }

            m_LiveContentFileHelper?.Dispose();
            //SetDebugDisabled();

            base.Unload();
        }

        protected override void LoadManifest(ContentVersionManifest manifest)
        {
            if (m_CollectionsWithError != null)
            {
                m_CollectionsWithError.Clear();
            }

            base.LoadManifest(manifest);
        }

        private string GetViewFileName(string viewID) => LiveContentConsts.VIEW_PREFIX_SEP + viewID;

        protected override byte[] OpenFile(string name)
        {
            return m_LiveContentFileHelper.OpenFile(name);
        }

        private static IEnumerable<Type> GetSubTypes<T>(Assembly assembly)
        {
            if (assembly == null)
            {
                return Enumerable.Empty<Type>();
            }

            return assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(T)) && !t.IsAbstract);
        }

        public bool GetContentName(ContentSettings settings, out string contentName)
        {
            contentName = GetContentName(settings.ID);
            return !string.IsNullOrEmpty(contentName);
        }

        public IEnumerable<ContentTypeInfo> GetContentTypeInfos()
        {
            if (m_ContentTypeInfos != null)
            {
                return m_ContentTypeInfos;
            }

            return Enumerable.Empty<ContentTypeInfo>();
        }

        public bool IsContentLoaded(string collectionName)
        {
            return m_LoadedCollections.ContainsKey(collectionName);
        }

        public bool HasContentError(string collectionName)
        {
            return m_CollectionsWithError.Contains(collectionName);
        }

        public int CountLoadedContent(string collectionName, Func<ContentSettings, bool> predicate)
        {
            if (m_LoadedCollections.ContainsKey(collectionName))
            {
                return m_LoadedCollections[collectionName].Count(predicate);
            }

            return 0;
        }

        private static string GetViewCollectionName(Type viewType)
        {
            return viewType.Name;
        }

        public void UnloadBundles()
        {

        }
    }
}
