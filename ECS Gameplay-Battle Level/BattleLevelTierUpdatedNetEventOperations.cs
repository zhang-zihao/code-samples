using Tachyon.Serialization;
using Zero.Model.NetEvents;

namespace Zero.Net.NetEventSerialization
{
    public static class BattleLevelTierUpdatedNetEventOperations
    {
        public static byte[] SerializeNetEventData(in BattleLevelTierUpdatedNetEventData netEventData)
        {
            using (TachyonStore store = TachyonStore.Get())
            {
                store.PushVlint(netEventData.NetEntityId);
                store.PushS32(netEventData.NewTier);
                return store.GetData();
            }
        }

        public static bool DeSerializeNetEventData(byte[] objects, out BattleLevelTierUpdatedNetEventData netEventData)
        {
            using (TachyonStore store = TachyonStore.Get(objects))
            {
                netEventData = default;
                return store
                           ?.TryPopVlintAsU32(out netEventData.NetEntityId)
                           ?.TryPopS32(out netEventData.NewTier)
                       != null;
            }
        }
    }
}