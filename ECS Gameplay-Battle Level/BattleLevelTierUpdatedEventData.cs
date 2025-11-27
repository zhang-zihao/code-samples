// *************************************************************************************
// File Name:  BattleLevelTierUpdatedEventData.cs
// Purpose:     Event data created when the server requests the client to Update a character's battle level tier
// (used only client side)
// Project:     Laser
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// *************************************************************************************

using Kodama.GameCore.KodamaECS;

namespace Zero.Component.EventData
{
    [DataComponent]
    public struct BattleLevelTierUpdatedEventData
    {
        public EntityId NetEntityId;
        public int NewTier;
    }
}