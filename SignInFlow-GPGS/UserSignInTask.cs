using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Falcon;
using Falcon.Command.Core;
using Falcon.Configs;
using Falcon.Core;
using Falcon.Fetcher;
using Falcon.Tasks;
using FalconShared;
using UnityEngine;
using WarbeastShared;
using Zenject;

namespace Game
{
    public class UserSignInTask : Task3<bool>
    {
        private readonly GlobalConf _globalConf;
        private readonly string _fileKey = "MetaDataRequest";
        private string _configToken;
        private bool _isNewUser;

        public UserSignInTask(GlobalConf globalConf)
        {
            _globalConf = globalConf;
        }

        protected override async Task<bool> OnExecute()
        {
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing",_profileRef);
            }
            
            MetadataPatchModel metaDataPatchModel = await GetMetaDataPatchModel();
            
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing_GettingDeviceId",_profileRef + "_Initializing");
            }
            string deviceId = FileUtility.GetDeviceID();
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Initializing_GettingDeviceId");
            }
            
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing_DeviceTokenManagementSystem",_profileRef + "_Initializing");
            }
            DeviceTokenManagementSystem tokenManagementSystem =
                GameDiResolver.GetRootContainer().TryResolve<DeviceTokenManagementSystem>();
            UserDeviceToken userDeviceToken = tokenManagementSystem.DeviceToken;
            
            InitPlayerSettingsConf initPlayerSettingsConf = GameDiResolver.GetRootContainer().Resolve<InitPlayerSettingsConf>();
            
            SignInCommandHandlerData requestData = new SignInCommandHandlerData();
            FLogger.Debug("[Progress Conflict]Sign In Task: userDeviceToken is {0}", tokenManagementSystem.DeviceToken.Token);
            if (FDeviceType.IsAndroid())
            {
                /*if (initPlayerSettingsConf != null && initPlayerSettingsConf.CheckForProgressConflict)
                {*/
                    FLogger.Debug("[Progress Conflict]Sign In: Doing google silent sign");
                    //if android platform we need to check for silent login
                    PlatformLoginResult loginResult = await PlatformLoginFactory.GooglePlayInstance.DoLogin(this.CancellationTokenSource, false);
                    if (loginResult.Exception == null)
                    {
                        requestData.LinkAuthCommandHandlerData = new LinkAuthCommandHandlerData();
                        requestData.LinkAuthCommandHandlerData.AuthId = loginResult.UserId;
                        requestData.LinkAuthCommandHandlerData.AuthIdType = AuthIdType.GooglePlay;
                    
                        GooglePlayAuthPlatformData googlePlayAuthPlatformData = new GooglePlayAuthPlatformData();
                        googlePlayAuthPlatformData.Email = loginResult.Email;
                        googlePlayAuthPlatformData.AuthorizationToken = loginResult.AuthorizationToken;
                        googlePlayAuthPlatformData.FullName = loginResult.FullName;
                        googlePlayAuthPlatformData.IdentityToken = loginResult.IdentityToken;
                        requestData.LinkAuthCommandHandlerData.AuthPlatformData = googlePlayAuthPlatformData;

                        FLogger.Debug("[GoogleSignIn] Google Sign In: googlePlayAuthPlatformData.Email is {0}, googlePlayAuthPlatformData.AuthorizationToken is {1}, " +
                                      "googlePlayAuthPlatformData.FullName is {2}, googlePlayAuthPlatformData.IdentityToken is {3}", 
                            googlePlayAuthPlatformData.Email,googlePlayAuthPlatformData.AuthorizationToken,googlePlayAuthPlatformData.FullName,googlePlayAuthPlatformData.IdentityToken,FLogTag.Misc);
                    }
                    else
                    {
                        if (loginResult.Exception != null)
                        {
                            FLogger.Debug("[GoogleSignIn] Google Sign In: Google play native login has error. Error Code {0}, Error Message: {1}. loginResult.Email is {2}, loginResult.AuthorizationToken is {3}, loginResult.FullName is {4}, loginResult.IdentityToken is {5}", 
                                loginResult?.Exception.ErrorCode, loginResult?.Exception.Message, loginResult?.Email, loginResult?.AuthorizationToken, loginResult?.FullName, loginResult?.IdentityToken, FLogTag.Misc);
                        }
                    }

                    //if android platform we force user to login by google auth, so if no auth, redirect user to relogin and prompt again
                    if (requestData.LinkAuthCommandHandlerData == null ||
                        String.IsNullOrEmpty(requestData.LinkAuthCommandHandlerData?.AuthId) ||
                        requestData.LinkAuthCommandHandlerData?.AuthPlatformData == null)
                    {
                        ThrowException(new FException(WarbeastErrorCodes.AUTH_PLATFORM_TOKEN_VERIFICATION_FAILED));
                    }
                /*}
                else
                {
                    FLogger.Debug("[Progress Conflict]Sign In: Google silent sign in and Resolve flow is DISABLED as initPlayerSettingsConf.CheckForProgressConflict is false");
                }*/
            }
            
            if (FDeviceType.IsUPlay())
            {
                PlatformLoginResult loginResult = await PlatformLoginFactory.UPlayInstance.DoLogin(this.CancellationTokenSource, true);
                requestData.LinkAuthCommandHandlerData = new LinkAuthCommandHandlerData();
                UPlayAuthPlatformData uPlayAuthPlatformData = new UPlayAuthPlatformData();
                uPlayAuthPlatformData.FullName = loginResult.FullName;
                requestData.LinkAuthCommandHandlerData.AuthPlatformData = uPlayAuthPlatformData;
            }
            
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Initializing_DeviceTokenManagementSystem");
            }
            
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing_Manifest",_profileRef + "_Initializing");
            }
            string manifestHash = "";
            FetcherHandler fetcherHandler = GameDiResolver.GetRootContainer().TryResolve<FetcherHandler>();
            if (fetcherHandler == null)
            {
                ThrowException("can not find fetcher handler");
            }

            if (_globalConf.EnablePatching)
            {
                manifestHash = fetcherHandler.ManifestHash;
            }
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Initializing_Manifest");
            }

            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing_SetTokens",_profileRef + "_Initializing");
            }
            GameDiResolver.GetRootContainer().Resolve<WebGateway>().SetTokens(_configToken);
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Initializing_SetTokens");
            }
            
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Initializing");
            }
            
            requestData.Language = DeviceUtils.Language();
            requestData.DeviceId = deviceId;
            requestData.ManifestHash = manifestHash;
            requestData.UserDeviceToken = FDeviceType.IsUPlay()?null:userDeviceToken.Token;
            requestData.DisplayVersion = Application.version;

            BasicCommandTask signingTask =
                CommandFactory.CreateCommandTask<SignInCommandHandlerBase, SignInCommandHandlerData>(requestData);
            if (_enabledProfiling)
            {
                signingTask.EnableProfiling(_profileRef + "SignInCommandHandler",_profileRef);
            }
            await ExecuteBlockingChild(signingTask);
            if (signingTask.HasError)
            {
                ThrowException(signingTask.Error);
            }

            SignInCommandHandlerReturnData result = signingTask.Result as SignInCommandHandlerReturnData;
            ManifestData manifestData = GetManifestData(result);

            if (manifestData == null)
            {
                FLogger.Debug("server manifest is null", FLogTag.Loading);
            }
            else
            {
                FLogger.Debug("server manifest timestamp is {0}", manifestData.Hash, FLogTag.Loading);
            }

            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef+"_PatchGlobalConf",_profileRef);
            }
            PatchGlobalConf(result);
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef+"_PatchGlobalConf");
            }
            if (result.RequireRedirection)
            {
                WebGateway gateway = GameDiResolver.GetRootContainer().TryResolve<WebGateway>();
                FLogger.Debug("Server Redirecting to : {0}", _globalConf.GameServer, FLogTag.Misc);
                gateway.UpdateUrl(_globalConf.GameServer);
                ThrowException(new FException(WarbeastErrorCodes.AUTH_CLIENT_REDIRECTION));
            }
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef+"_FetcherInitialize",_profileRef);
            }
            if (fetcherHandler!=null && _globalConf.EnablePatching && manifestData != null)
            {
                await fetcherHandler.FinalizeManifest(
                    manifestData.Hash,
                    manifestData.Manifest,_enabledProfiling?_profileRef:null);
            }
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef+"_FetcherInitialize");
            }
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef+"_Cache",_profileRef);
            }
            if (result.MetadataPatchModel != null)
            {
                metaDataPatchModel = result.MetadataPatchModel;
                _configToken = CacheResponse(metaDataPatchModel);
                GameDiResolver.GetRootContainer().Resolve<WebGateway>().UpdateConfigToken(_configToken);
            }
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef+"_Cache");
            }
            
            DiContainer rootContainer = GameDiResolver.GetRootContainer();

            PatchedConfs patchedConf = await GetPatchedMegaConf(metaDataPatchModel);
            if (!rootContainer.HasBinding<PatchedConfs>())
                rootContainer.BindInstance(patchedConf).AsCached();
            else
                rootContainer.Rebind<PatchedConfs>().FromInstance(patchedConf);

            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_CodePatch",_profileRef);
            }
            ApplyLocalPatch(metaDataPatchModel);
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_CodePatch");
            }
            
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Finalizing",_profileRef);
            }

            // Set Id to BasicSingleKeySplitConfWithId
            var task = new SetIdSingleKeySplitConfTask3(rootContainer, result.ShadowId);
            await task.ProcessExecute();
            FS.DiCore.Container.UnbindId<string>(FContainerConstants.EXECUTING_CONFIG_TOKEN_CONTAINER_ID);
            FS.DiCore.Container.BindInstance(_configToken)
                .WithId(FContainerConstants.EXECUTING_CONFIG_TOKEN_CONTAINER_ID);

            FS.DiCore.Container.UnbindId<string>(FContainerConstants.EXECUTING_DYNAMIC_TOKEN_ID);
            FS.DiCore.Container.BindInstance(result.DynamicToken)
                .WithId(FContainerConstants.EXECUTING_DYNAMIC_TOKEN_ID);

            if (!FDeviceType.IsAndroid())
            {
                tokenManagementSystem.UpdateLastUserDeviceToken(result.DeviceToken);
            }

            SetupUser(result.UserId, result.Token, result.InitUserVO.UserVO.LastSessionId, result.IsNewUser);
            UserInitData userInitData = GameDiResolver.GetRootContainer().TryResolve<UserInitData>();
            if (userInitData == null)
            {
                userInitData = new UserInitData();
                GameDiResolver.GetRootContainer().BindInstance(userInitData);
            }

            userInitData.InitUserVO = result.InitUserVO;
            userInitData.UserId = result.UserId;
            userInitData.IsNewUser = _isNewUser;

            if (FDeviceType.IsUPlay())
            {
                
            }
            
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Finalizing");
            }

            SetSignInResultData(requestData.LinkAuthCommandHandlerData, result);

            return true;
        }

        private void SetSignInResultData(LinkAuthCommandHandlerData linkAuthCommandHandlerData, SignInCommandHandlerReturnData returnData)
        {
#if UNITY_ANDROID
            var googleConflictResolverSystem = GameDiResolver.GetRootContainer().TryResolve<GoogleConflictResolverSystem>();
            if (googleConflictResolverSystem != null)
            {
                googleConflictResolverSystem.SignInResult = returnData;
                googleConflictResolverSystem.LinkAuthCommandData = linkAuthCommandHandlerData;
            }
#endif
        }

        private ManifestData GetManifestData(SignInCommandHandlerReturnData result)
        {
            ManifestData manifestData = null;
            if (result.ManifestContainer != null)
            {
                byte[] manifestBytes = result.ManifestContainer.ManifestBytes;
                if (manifestBytes != null)
                {
                    manifestData = FProtobuf.Deserialize<ManifestData>(manifestBytes);
                }
            }
            return manifestData;
        }
        
        private async Task<PatchedConfs> GetPatchedMegaConf(MetadataPatchModel patchModel)
        {
            PatchedConfs patchedConfs = null;
            byte[] bytes = patchModel?.PatchedConfContainer?.PatchedConfsBytes;
            await CustomAwaiters.SwitchToThreadPool();
            if (bytes != null)
            {
                patchedConfs = FProtobuf.Deserialize<PatchedConfs>(bytes);
            }
            await CustomAwaiters.SwitchToMainThread();
            return patchedConfs;
        }

        

        /**
         *
         * Utility Methods
         */

        private void PatchGlobalConf(SignInCommandHandlerReturnData result)
        {
            string globalConf = result.GlobalConf;
            if (!string.IsNullOrEmpty(globalConf))
            {
                FS.Cf.JsonConfigurator.PopulateObject(globalConf, _globalConf);
                _globalConf.ConfLoaded();
                FLogger.Debug("Patch Global Conf  from server with data {0}",
                    globalConf, FLogTag.Task | FLogTag.Conf | FLogTag.Loading);
            }
        }

        protected async Task<MetadataPatchModel> GetMetaDataPatchModel()
        {
            string configToken;
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing_SwitchingToThreadPool",_profileRef + "_Initializing");
            }
            await CustomAwaiters.SwitchToThreadPool();
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Initializing_SwitchingToThreadPool");
            }
            MetadataPatchModel metaDataPatchModel = GetLastMetaDataPatchModel(out configToken);
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing_SwitchingToMainThread",_profileRef + "_Initializing");
            }
            await CustomAwaiters.SwitchToMainThread();
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Initializing_SwitchingToMainThread");
            }
            
            if (metaDataPatchModel == null)
                metaDataPatchModel = new MetadataPatchModel();

            this._configToken = configToken;
            return metaDataPatchModel;
        }

        private MetadataPatchModel GetLastMetaDataPatchModel(out string configToken)
        {
            configToken = "";
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing_LastMetadata_ReadingFile",_profileRef + "_Initializing");
            }
            byte[] bytes = FileUtility.ReadAllBytes(GetTempFilePath());
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Initializing_LastMetadata_ReadingFile");
            }
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing_LastMetadata_Decrypting",_profileRef + "_Initializing");
            }
            if (bytes != null)
                bytes = EncryptionUtility.DecryptByteArray(bytes, EncryptionUtility.EncryptionType.AES, GetKey(),
                    GetIV());
            if (_enabledProfiling)
            {
                FProfiler.PopReference(_profileRef + "_Initializing_LastMetadata_Decrypting");
            }
            
            if (_enabledProfiling)
            {
                FProfiler.PushReference(_profileRef + "_Initializing_LastMetadata_Computing",_profileRef + "_Initializing");
            }

            if (bytes == null)
            {
                if (_enabledProfiling)
                {
                    FProfiler.PopReference(_profileRef + "_Initializing_LastMetadata_Computing");
                }
                return null;
            }
            try
            {
                uint crc = Crc32Algorithm.Compute(bytes);
                if (_enabledProfiling)
                {
                    FProfiler.PopReference(_profileRef + "_Initializing_LastMetadata_Computing");
                }
                configToken = crc.ToString();
                
                if (_enabledProfiling)
                {
                    FProfiler.PushReference(_profileRef + "_Initializing_LastMetadata_Deserializing",_profileRef + "_Initializing");
                }
                MetadataPatchModel lastMetaDataPatchModel = FProtobuf.Deserialize<MetadataPatchModel>(bytes);
                if (_enabledProfiling)
                {
                    FProfiler.PopReference(_profileRef + "_Initializing_LastMetadata_Deserializing");
                }
                
                return lastMetaDataPatchModel;
            }
            catch (Exception e)
            {
                FLogger.Error("Cannot Deserialize MetadataCacheModel last copy , Error {0}", e.Message, FLogTag.Misc | FLogTag.Task);
                return null;
            }
        }

        private string GetTempFilePath()
        {
            return FPathResolver.TempDataDirectory + _fileKey + FVersion.ClientVersionInfo.ToString();
        }

        private static string GetKey()
        {
            string clientVersion = FVersion.ClientVersionInfo.ToString();
            string buildTime = FVersion.BuildTime;
            string buildType = FVersion.Environment.ToString();
            string md5Hash = EncryptionUtility.GetMd5Hash(clientVersion + buildTime + buildType + "57h65hreg34fg34fws");
            return md5Hash;
        }

        private static string GetIV()
        {
            string clientVersion = FVersion.ClientVersionInfo.ToString();
            string buildTime = FVersion.BuildTime;
            string buildType = FVersion.Environment.ToString();
            string md5Hash =
                EncryptionUtility.GetMd5Hash(clientVersion + buildTime + buildType + "67ytjhnbe4tr2fsdf54");
            md5Hash = md5Hash.Substring(0, 16);
            return md5Hash;
        }

        private string CacheResponse(MetadataPatchModel patchModel)
        {
            try
            {
                byte[] bytes = FProtobuf.Serialize(patchModel);
                byte[] encryptByteArray =
                    EncryptionUtility.EncryptByteArray(bytes, EncryptionUtility.EncryptionType.AES, GetKey(), GetIV());
                FileUtility.WriteAllBytes(GetTempFilePath(), encryptByteArray);
                uint crc = Crc32Algorithm.Compute(bytes);
                return crc.ToString();
            }
            catch (Exception e)
            {
                FLogger.Error("Cannot write the data to the file , error {0}",
                    e.Message, FLogTag.Loading | FLogTag.Task);
            }

            return "";
        }

        private void ApplyLocalPatch(MetadataPatchModel metaDataPatchModel)
        {
            if (!_globalConf.UseLocalPatch)
            {
                //use server
                if (metaDataPatchModel != null)
                    IFixEventsEvents.ApplyIFixPatch.Invoke(metaDataPatchModel.Patch);
            }
            else
            {
                Url url = GamePathResolver.GetCodePatchFolderUrl();
                var folderLoaderTask = new MultiLookupFolderLoaderTask(url);
                folderLoaderTask.EndEvent.AddListener(OnFilesLoaded);
                folderLoaderTask.Execute();
            }
        }

        private void OnFilesLoaded(BasicTask3<Dictionary<string, byte[]>> arg1, Dictionary<string, byte[]> arg2,
            Exception arg3)
        {
            List<InjectPatch> patch = new List<InjectPatch>();
            foreach (KeyValuePair<string, byte[]> file in arg2)
            {
                InjectPatch injectPatch = new InjectPatch();
                string assemblyName = Path.GetFileNameWithoutExtension(file.Key);
                injectPatch.AssemblyName = assemblyName;
                injectPatch.PatchData = file.Value;
                patch.Add(injectPatch);
            }

            IFixEventsEvents.ApplyIFixPatch.Invoke(patch);
        }

        private void SetupUser(string userId, string token, string sessionId, bool isNewUser)
        {
            DiContainer userContainer = GameDiResolver.CreateUserContainer();
            userContainer.BindInstance(userId).WithId(FContainerConstants.EXECUTING_USER_CONTAINER_ID);
            userContainer.BindInstance(token).WithId(FContainerConstants.EXECUTING_USER_TOKEN_CONTAINER_ID);
            userContainer.BindInstance("CLIENT").WithId(FContainerConstants.EXECUTING_REQUEST_CONTAINER_ID);
            userContainer.Bind<FSIdGenerator>().AsSingle();
            userContainer.BindInterfacesAndSelfTo<CommandTriggerFacade>().AsSingle();
            userContainer.Bind<FSChangelistFacade>().AsSingle();
            userContainer.Bind<FSVOChangelistManager>().AsSingle();
            userContainer.Bind<EventCollector>().AsSingle();
            userContainer.Bind<FSChangelistFacadeInternal>().AsTransient();
            userContainer.Bind<CounterSystem>().AsSingle();
            userContainer.Bind<UserSharedEvents>().AsSingle();
            userContainer.Bind<WarBeastRandom>().AsSingle();
            userContainer.Bind<WarBeastChangelistApplier>().AsSingle();

            // Command Event Binding
            //FalconShared.CommandEventBinder.Bind(userContainer);
            WarbeastShared.CommandEventBinder.Bind(userContainer);

            NoDataFacade dataFacade = new NoDataFacade();
            userContainer.BindInterfacesAndSelfTo<NoDataFacade>().FromInstance(dataFacade).AsSingle();

            this._isNewUser = isNewUser;
        }

    }
}