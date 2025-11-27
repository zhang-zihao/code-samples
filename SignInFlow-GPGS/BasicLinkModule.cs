using System;
using System.Threading;
using System.Threading.Tasks;
using Falcon.Command.Core;
using Falcon.Core;
using FalconShared;
using WarbeastShared;
using Zenject;
using System.Collections.Generic;

namespace Game
{
    public abstract class BasicLinkModule : IDisposable
    {
        public readonly AuthIdType IdType;
        public readonly bool IsEnabled;
        private IconModel _enabledIconModel;
        private IconModel _disabledIconModel;

        [Inject] private DeviceLinkSystem _deviceLinkSystem;
        [Inject] protected UserEvents UserEvents;
        [Inject] private DeviceTokenManagementSystem _deviceTokenManagementSystem;
        protected BasicLinkModule(BasicLinkModuleParams linkModuleParams)
        {
            IdType = linkModuleParams.IDType;
            IsEnabled = linkModuleParams.IsEnabled;
            _enabledIconModel = linkModuleParams.EnabledIconModel;
            _disabledIconModel = linkModuleParams.DisabledIconModel;
        }

        public void SetData(UserAuth auth)
        {
            this.Auth = auth;
        }

        public string LinkedState
        {
            get
            {
                if (IsLinked)
                    return "Is" + AuthIdTypeHelper.ToString(IdType) + "LinkedTrue";
                else
                    return "Is" + AuthIdTypeHelper.ToString(IdType) + "LinkedFalse";
            }
        }
        public string EnabledState
        {
            get
            {
                if (IsEnabled)
                    return "Is" + AuthIdTypeHelper.ToString(IdType) + "ActiveTrue";
                else
                    return "Is" + AuthIdTypeHelper.ToString(IdType) + "ActiveFalse";
            }
        }

        public IconModel EnableIconModel => _enabledIconModel;
        public IconModel DisabledIconModel => _disabledIconModel;
        
        public UserAuth Auth { get; private set; }

        public bool IsLinked
        {
            get
            {
                if (Auth == null)
                    return false;
                if (Auth.AuthId == null)
                    return false;
                return true;
            }
        }

        public abstract string LinkLocaleString();
        public abstract string SwitchLocaleString();
        public virtual void Dispose()
        {
            
        }

        public  abstract Task<bool> StartLinking(CancellationTokenSource cancellationTokenSource);
        
        //public  abstract Task<bool> StartLinkingWithSpecificUserId(CancellationTokenSource cancellationTokenSource, string userId);
        public abstract Task<Dictionary<string, ConflictUserModel>> CheckForConflictProgress(CancellationTokenSource cancellationTokenSource,string emailInput = "");

        public abstract Task<bool> StartUnLinking(CancellationTokenSource cancellationTokenSource);

        public abstract Task<SwitchAccountResult> StartSwitchAccount(CancellationTokenSource cancellationTokenSource);

        protected async Task<bool> CallUnlinkCommandHandler(string authId,AuthIdType authIdType, AuthPlatformData authPlatformData)
        {
            UnlinkAuthCommandHandlerData data = new UnlinkAuthCommandHandlerData();
            data.AuthIdType = authIdType;
            data.AuthId = authId;
            data.AuthPlatformData = authPlatformData;
            BasicCommandTask logoutCommandHandler = CommandFactory.CreateCommandTask<UnlinkAuthCommandHandlerBase, UnlinkAuthCommandHandlerData>(data);
            await logoutCommandHandler.ProcessExecute();
            if (logoutCommandHandler.HasError)
                return false;
            return true;
        }
        protected async Task<bool> CallLinkCommandHandler(string authId,AuthIdType authIdType , AuthPlatformData authPlatformData)
        {
            LinkAuthCommandHandlerData data = new LinkAuthCommandHandlerData();
            data.AuthIdType = authIdType;
            data.AuthId = authId;
            data.AuthPlatformData = authPlatformData;
            
            BasicCommandTask linkCommandHandlerTask = CommandFactory.CreateCommandTask<LinkAuthCommandHandlerBase, LinkAuthCommandHandlerData>(data);
            await linkCommandHandlerTask.ProcessExecute();
            if (linkCommandHandlerTask.HasError)
                return false;

            return true;
        }

        protected async Task<Dictionary<string, ConflictUserModel>> CallFindAllUserProgressCommandHandler(string authId, AuthIdType authIdType,
            AuthPlatformData authPlatformData, string emailInput = "")
        {
            FindUserProgressCommandHandlerData data = new FindUserProgressCommandHandlerData();
            data.LinkAuthCommandHandlerData = new LinkAuthCommandHandlerData()
            {
                AuthIdType = authIdType,
                AuthId = authId,
                AuthPlatformData = authPlatformData
            };
            data.UserDeviceToken = _deviceTokenManagementSystem.DeviceToken.Token;
            data.UserEmailInput = emailInput;
            data.DeviceId = FileUtility.GetDeviceID();
            
            BasicCommandTask findProgressTask = CommandFactory.CreateCommandTask<FindUserProgressCommandHandlerBase, FindUserProgressCommandHandlerData>(data);
            await findProgressTask.ProcessExecute();
            if (findProgressTask.HasError)
                return null;
            if (findProgressTask.Result is FindUserProgressCommandHandlerReturnData handlerReturnData)
                return handlerReturnData.OtherProgress;
            return null;
        }
        
        protected async Task<SwitchAccountResult> CallSwitchCommandHandler(string authId,AuthIdType authIdType , AuthPlatformData authPlatformData)
        {
            SwitchAccountResult result = new SwitchAccountResult();
            result.IsSuccess = false;
            
            SwitchAccountCommandHandlerData data = new SwitchAccountCommandHandlerData();
            data.AuthIdType = authIdType;
            data.AuthId = authId;
            data.AuthPlatformData = authPlatformData;
            bool isLoggedInWithId = _deviceLinkSystem.IsLoggedInWithId(authIdType,authId);
            if (isLoggedInWithId)
            {
                UIUtils.ShowFException(new FException(WarbeastErrorCodes.ALREADY_LOGGED_IN));
                return result;
            }
            
            BasicCommandTask switchCommandHandler = CommandFactory.CreateCommandTask<SwitchAccountCommandHandlerBase, SwitchAccountCommandHandlerData>(data);
            await switchCommandHandler.ProcessExecute();
            if (switchCommandHandler.HasError)
                return result;
            SwitchAccountCommandHandlerReturnData serverResponse = (SwitchAccountCommandHandlerReturnData)switchCommandHandler.Result;
            result.IsSuccess = true;
            result.UserToken = serverResponse.UserDeviceToken;
            return result;
        }

        public static async Task<bool> CallDeleteUserCommandHandler(string authId, AuthIdType authIdType,
            AuthPlatformData authPlatformData)
        {
            LinkAuthCommandHandlerData data = new LinkAuthCommandHandlerData();
            data.AuthIdType = authIdType;
            data.AuthId = authId;
            data.AuthPlatformData = authPlatformData;
            
            BasicCommandTask deleteCommandHandlerTask = CommandFactory.CreateCommandTask<DeleteAccountCommandHandlerBase, LinkAuthCommandHandlerData>(data);
            
            await deleteCommandHandlerTask.ProcessExecute();
            if (deleteCommandHandlerTask.HasError)
                return false;
            return true;
        }

        public  abstract Task<bool> DeleteAccount(CancellationTokenSource cancellationTokenSource);

    }

    public struct BasicLinkModuleParams
    {
        public AuthIdType IDType;
        public IconModel EnabledIconModel;
        public IconModel DisabledIconModel;
        public bool IsEnabled;

        public BasicLinkModuleParams(AuthIdType idType, IconModel enabledIconModel, IconModel disabledIconModel, bool isEnabled)
        {
            IDType = idType;
            EnabledIconModel = enabledIconModel;
            DisabledIconModel = disabledIconModel;
            IsEnabled = isEnabled;
        }
    }
    
    public class SwitchAccountResult
    {
        public bool IsSuccess;
        public string UserToken;
        public string AuthId;
    }
}