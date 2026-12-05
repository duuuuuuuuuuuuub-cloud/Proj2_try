using System.Collections.Generic;
using UnityEngine;

namespace DuuuMiniGame.Skin
{
    [CreateAssetMenu(fileName = "PlayerSkinDatabase", menuName = "duuuMiniGame/Character Skin Database", order = 0)]
    public class CharacterSkinDatabase : ScriptableObject
    {
        public List<CharacterSkinData> skins = new List<CharacterSkinData>();

        private Dictionary<string, int> _idToIndex;

        public int Count => skins != null ? skins.Count : 0;

        public CharacterSkinData GetByIndex(int index)
        {
            if (skins == null || skins.Count == 0)
                return null;

            int clamped = ((index % skins.Count) + skins.Count) % skins.Count;
            return skins[clamped];
        }

        public CharacterSkinData GetById(string skinId)
        {
            int index = GetIndexById(skinId);
            return index >= 0 ? skins[index] : null;
        }

        public int GetIndexById(string skinId)
        {
            if (string.IsNullOrEmpty(skinId) || skins == null || skins.Count == 0)
                return -1;

            EnsureCache();
            return _idToIndex.TryGetValue(skinId, out int index) ? index : -1;
        }

        public void RebuildCache()
        {
            _idToIndex = null;
            EnsureCache();
        }

        private void OnEnable()
        {
            _idToIndex = null;
        }

        private void EnsureCache()
        {
            if (_idToIndex != null)
                return;

            _idToIndex = new Dictionary<string, int>(skins.Count);
            for (int i = 0; i < skins.Count; i++)
            {
                var skin = skins[i];
                if (skin != null && !string.IsNullOrEmpty(skin.skinId) && !_idToIndex.ContainsKey(skin.skinId))
                {
                    _idToIndex.Add(skin.skinId, i);
                }
            }
        }
    }
}
