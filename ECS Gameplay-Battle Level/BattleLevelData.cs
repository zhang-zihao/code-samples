// *************************************************************************************
// File Name:   BattleLevelData.cs
// Purpose:     In Battle Level Data for Score Scaling
// Project:     Zero
// Author:      Zihao Zhang
// Copyright:   2025 Ubisoft Abu Dhabi
// *************************************************************************************

using Kodama.GameCore.KodamaECS;

namespace Zero.Component
{
    [DataComponent]
    public class BattleLevelData
    {
        public int Xp;
        public int ScoreFromKill;
        public int ScoreFromIngredient;
    }
}