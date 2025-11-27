using Kodama.GameCore;
using Zero.Model;
using Zero.Rules.Content;

namespace Zero.GameModeSetups
{
    public class ContentDownloadSetup : GameModeSetup, ILoadingConfigProvider
    {
        public LoadingConfig LoadingConfiguration
        {
            get
            {
                LoadingConfig loadingConfiguration = new LoadingConfig(false, true, false, true, true, 0, true) { LoadingRange = 0.05f };
                //Temp only for content specific loadings
                loadingConfiguration.SetCustomLoadingUpdate();
                return loadingConfiguration;
            }
        }

        public override int Id => (int)ClientSetupId.ContentDownloadSetup;

        public override IRulesOrder RulesOrder => new ContentDownloadRulesOrder();

        public override void AddRules(IRuleCollector rules)
        {
            rules.Add(new ContentUpdateRule());
        }
    }
}
