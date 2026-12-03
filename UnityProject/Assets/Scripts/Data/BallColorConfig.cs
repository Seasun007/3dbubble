using UnityEngine;
using System.Collections.Generic;

namespace HexBubble
{
    [CreateAssetMenu(fileName = "BallColorConfig", menuName = "Bubble Game/BallColorConfig")]
    public class BallColorConfig : ScriptableObject
    {
        [System.Serializable]
        public class ColorEntry
        {
            public string colorName; // 你自己看的备注
            public Material material; // 核心：材质
        }
        public List<ColorEntry> colors = new List<ColorEntry>();
    }
}