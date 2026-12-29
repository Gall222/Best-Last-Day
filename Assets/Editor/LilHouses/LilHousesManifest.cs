using System;
using System.Collections.Generic;
using UnityEngine;

namespace LilHouses.Editor
{
    internal sealed class LilHousesManifest : ScriptableObject
    {
        internal const string Location = LilHousesGeneratorSettings.Data + "/Manifest.asset";

        [Serializable]
        internal sealed class Entry
        {
            public string path;
            public string guid;
            public string fileHash;
            public string inputs;
            public Category category;
        }

        public List<Entry> entries = new();
    }
}
