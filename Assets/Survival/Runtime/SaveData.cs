using System;
using System.Collections.Generic;
using UnityEngine;
namespace SurvivalWorld
{
    [Serializable] public sealed class PlayerRecord
    {
        public string profile; public Vector3 position;
        public float yaw,hunger=100,thirst=100,health=100;
        public int food=2,water=2,scrap,appearance;
        public int equipped, sidearmRounds=12, primaryRounds=25, sidearmReserve=48, primaryReserve=75, targetHits;
    }
    [Serializable] public sealed class SaveData
    {
        public int version=3, seed;
        public float hours=9;
        public List<PlayerRecord> players=new();
        public PlayerRecord Find(string name)=>players.Find(p=>p.profile==name);
    }
}
