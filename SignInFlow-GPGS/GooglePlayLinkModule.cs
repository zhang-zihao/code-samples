using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Falcon;
using FalconShared;
using WarbeastShared;

namespace Game
{
    public class GooglePlayLinkModule : BasicLinkModule
    {
        
        private static IconModel _enabledIcon = new IconModel(IconType.Platform,new Dictionary<string, string> { { "Value" , "googleplay_icon_enabled" } }) ;
        private static IconModel _disabledIcon = new IconModel(IconType.Platform,new Dictionary<string, string> { { "Value" , "googleplay_icon_disabled" } }) ;
        
        public GooglePlayLinkModule(bool isEnabled) : base(new BasicLinkModuleParams(AuthIdType.GooglePlay,_enabledIcon,_disabledIcon,isEnabled)) 
        {
        }

        public override string LinkLocaleString()
        {
            if (IsLinked)
                return FS.Lm.GetValue("googleplay_linked",this.Auth.GetAuthDisplayName());
            else
                return FS.Lm.GetValue("link_with_googleplay");
        }

        public override string SwitchLocaleString()
        {
            return FS.Lm.GetValue("switch_with_googleplay");
        }

        public override async Task<bool> StartLinking(CancellationTokenSource cancellationTokenSource)
        {
            await GenericAssetsLoadingPopupTransparent.ShowLoading("desc_authenticating_googleplay");
            
            PlatformLoginResult loginResult = PlatformLoginFactory.GooglePlayInstance.GetCachedResult();
            
            GenericAssetsLoadingPopupTransparent.HideLoading("desc_authenticating_googleplay");

            if (loginResult == null)
                return false;
            
            if (loginResult.Exception != null)
            {
                UIUtils.ShowFException(loginResult.Exception);
                return false;
            }
            
            UserEvents.DeviceLinkStart.Invoke(IdType,loginResult.UserId);
            
            GooglePlayAuthPlatformData googlePlayAuthPlatformData = new GooglePlayAuthPlatformData();
            googlePlayAuthPlatformData.Email = loginResult.Email;
            googlePlayAuthPlatformData.AuthorizationToken = loginResult.AuthorizationToken;
            googlePlayAuthPlatformData.FullName = loginResult.FullName;
            googlePlayAuthPlatformData.IdentityToken = loginResult.IdentityToken;
            
            
            bool result = await CallLinkCommandHandler(loginResult.UserId, AuthIdType.GooglePlay,googlePlayAuthPlatformData);
            if (result)
            {
                UIUtils.ShowGenericPopup(FS.Lm.GetValue("desc_success_link_googleplay"),
                    FS.Lm.GetValue("btn_success_link"));
            }
            return result;
        }

        public override async Task<Dictionary<string, ConflictUserModel>> CheckForConflictProgress(CancellationTokenSource cancellationTokenSource, string emailInput = "")
        {
            await GenericAssetsLoadingPopupTransparent.ShowLoading("desc_authenticating_googleplay");
            
            PlatformLoginResult loginResult = await PlatformLoginFactory.GooglePlayInstance.DoLogin(cancellationTokenSource);
            
            GenericAssetsLoadingPopupTransparent.HideLoading("desc_authenticating_googleplay");
            if (loginResult == null)
                return null;
            
            if (loginResult.Exception != null)
            {
                UIUtils.ShowFException(loginResult.Exception);
                return null;
            }
            GooglePlayAuthPlatformData googlePlayAuthPlatformData = new GooglePlayAuthPlatformData();
            googlePlayAuthPlatformData.Email = loginResult.Email;
            googlePlayAuthPlatformData.AuthorizationToken = loginResult.AuthorizationToken;
            googlePlayAuthPlatformData.FullName = loginResult.FullName;
            googlePlayAuthPlatformData.IdentityToken = loginResult.IdentityToken;
            var result = await CallFindAllUserProgressCommandHandler(loginResult.UserId, AuthIdType.GooglePlay,
                googlePlayAuthPlatformData, emailInput);
            return result;
        }

        public override async Task<bool> StartUnLinking(CancellationTokenSource cancellationTokenSource)
        {
            await GenericAssetsLoadingPopupTransparent.ShowLoading("desc_authenticating_googleplay");
            
            PlatformLoginResult loginResult = await PlatformLoginFactory.GooglePlayInstance.DoLogin(cancellationTokenSource);
            
            GenericAssetsLoadingPopupTransparent.HideLoading("desc_authenticating_googleplay");
            
            if (loginResult == null)
                return false;
            
            if (loginResult.Exception != null)
            {
                UIUtils.ShowFException(loginResult.Exception);
                return false;
            }
            
            GooglePlayAuthPlatformData googlePlayAuthPlatformData = new GooglePlayAuthPlatformData();
            googlePlayAuthPlatformData.Email = loginResult.Email;
            googlePlayAuthPlatformData.AuthorizationToken = loginResult.AuthorizationToken;
            googlePlayAuthPlatformData.FullName = loginResult.FullName;
            googlePlayAuthPlatformData.IdentityToken = loginResult.IdentityToken;
            bool commandHandlerResult = await CallUnlinkCommandHandler(loginResult.UserId, AuthIdType.GooglePlay,googlePlayAuthPlatformData);
            return commandHandlerResult;
        }

        public override async Task<SwitchAccountResult> StartSwitchAccount(CancellationTokenSource cancellationTokenSource)
        {
            await GenericAssetsLoadingPopupTransparent.ShowLoading("desc_authenticating_googleplay");
            
            SwitchAccountResult result = new SwitchAccountResult();
            result.IsSuccess = false;
            PlatformLoginResult loginResult = await PlatformLoginFactory.GooglePlayInstance.DoLogin(cancellationTokenSource);
            
            GenericAssetsLoadingPopupTransparent.HideLoading("desc_authenticating_googleplay");
            
            if (loginResult == null)
                return result;
            
            if (loginResult.Exception != null)
            {
                UIUtils.ShowFException(loginResult.Exception);
                return result;
            }
            
            UserEvents.DeviceSwitchStart.Invoke(IdType,loginResult.UserId);
            GooglePlayAuthPlatformData googlePlayAuthPlatformData = new GooglePlayAuthPlatformData();
            googlePlayAuthPlatformData.Email = loginResult.Email;
            googlePlayAuthPlatformData.AuthorizationToken = loginResult.AuthorizationToken;
            googlePlayAuthPlatformData.FullName = loginResult.FullName;
            googlePlayAuthPlatformData.IdentityToken = loginResult.IdentityToken;
            SwitchAccountResult switchAccountResult = await CallSwitchCommandHandler(loginResult.UserId, AuthIdType.GooglePlay,googlePlayAuthPlatformData);
            switchAccountResult.AuthId = result.AuthId;
            return switchAccountResult;
        }

        public override async Task<bool> DeleteAccount(CancellationTokenSource cancellationTokenSource)
        {
            await GenericAssetsLoadingPopupTransparent.ShowLoading("desc_authenticating_googleplay");
            
            SwitchAccountResult result = new SwitchAccountResult();
            result.IsSuccess = false;
            PlatformLoginResult loginResult = await PlatformLoginFactory.GooglePlayInstance.DoLogin(cancellationTokenSource);
            
            GenericAssetsLoadingPopupTransparent.HideLoading("desc_authenticating_googleplay");
            
            
            if (loginResult == null)
                return false;
            
            if (loginResult.Exception != null)
            {
                UIUtils.ShowFException(loginResult.Exception);
                return false;
            }
            GooglePlayAuthPlatformData googlePlayAuthPlatformData = new GooglePlayAuthPlatformData();
            googlePlayAuthPlatformData.Email = loginResult.Email;
            googlePlayAuthPlatformData.AuthorizationToken = loginResult.AuthorizationToken;
            googlePlayAuthPlatformData.FullName = loginResult.FullName;
            googlePlayAuthPlatformData.IdentityToken = loginResult.IdentityToken;
            return await CallDeleteUserCommandHandler(loginResult.UserId, AuthIdType.GooglePlay,googlePlayAuthPlatformData);
        }
    }
}