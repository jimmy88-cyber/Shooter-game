// Copyright 2021, Infima Games. All Rights Reserved.

using UnityEngine;

namespace InfimaGames.LowPolyShooterPack
{
    public class Inventory : InventoryBehaviour
    {
        #region FIELDS
        
        /// <summary>
        /// Array of all weapons. These are gotten in the order that they are parented to this object.
        /// </summary>
        private WeaponBehaviour[] weapons;
        
        /// <summary>
        /// Currently equipped WeaponBehaviour.
        /// </summary>
        private WeaponBehaviour equipped;
        /// <summary>
        /// Currently equipped index.
        /// </summary>
        private int equippedIndex = -1;

        /// <summary>
        /// Strictly limits the player's usable loadout to at most 2 weapons (1 Primary + 1 Secondary Pistol).
        /// Starts with ONLY the Pistol (Handgun_03) until a Primary is bought in the Weapon Shop.
        /// </summary>
        private readonly System.Collections.Generic.List<int> allowedIndices = new System.Collections.Generic.List<int>(2);
        private int pistolIndex = -1;
        private int primaryIndex = -1;

        #endregion
        
        #region METHODS
        
        public override void Init(int equippedAtStart = 0)
        {
            //Cache all weapons. Beware that weapons need to be parented to the object this component is on!
            weapons = GetComponentsInChildren<WeaponBehaviour>(true);
            
            //Disable all weapons. This makes it easier for us to only activate the one we need.
            foreach (WeaponBehaviour weapon in weapons)
                weapon.gameObject.SetActive(false);

            // Find the starting pistol (Handgun / M1911) and restrict initial loadout to pistol ONLY
            pistolIndex = -1;
            primaryIndex = -1;
            allowedIndices.Clear();
            for (int i = 0; i < weapons.Length; i++)
            {
                string n = weapons[i].gameObject.name;
                if (n.IndexOf("Handgun", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("M1911", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    pistolIndex = i;
                    break;
                }
            }
            if (pistolIndex < 0 && weapons.Length > 0)
                pistolIndex = Mathf.Clamp(equippedAtStart, 0, weapons.Length - 1);

            if (pistolIndex >= 0)
                allowedIndices.Add(pistolIndex);

            //Equip pistol at match start.
            Equip(pistolIndex >= 0 ? pistolIndex : equippedAtStart);
        }

        public void SetPrimaryWeaponIndex(int newPrimaryIndex)
        {
            if (weapons == null || newPrimaryIndex < 0 || newPrimaryIndex >= weapons.Length)
                return;
            if (newPrimaryIndex == pistolIndex)
                return;

            primaryIndex = newPrimaryIndex;
            allowedIndices.Clear();
            allowedIndices.Add(primaryIndex);
            if (pistolIndex >= 0)
                allowedIndices.Add(pistolIndex);
        }

        public int GetPrimaryIndex() => primaryIndex;
        public int GetPistolIndex() => pistolIndex;
        public bool IsIndexAllowed(int index) => allowedIndices.Count == 0 || allowedIndices.Contains(index);

        public override WeaponBehaviour Equip(int index)
        {
            //If we have no weapons, we can't really equip anything.
            if (weapons == null || weapons.Length == 0)
                return equipped;
            
            //The index needs to be within the array's bounds.
            if (index < 0 || index > weapons.Length - 1)
                return equipped;

            // Enforce 2-weapon loadout limit: block equipping unbought weapons
            if (allowedIndices.Count > 0 && !allowedIndices.Contains(index))
                return equipped;

            //No point in allowing equipping the already-equipped weapon.
            if (equippedIndex == index)
                return equipped;
            
            //Disable the currently equipped weapon, if we have one.
            if (equipped != null)
                equipped.gameObject.SetActive(false);

            //Update index.
            equippedIndex = index;
            //Update equipped.
            equipped = weapons[equippedIndex];
            //Activate the newly-equipped weapon.
            equipped.gameObject.SetActive(true);

            //Return.
            return equipped;
        }
        
        #endregion

        #region Getters

        public override int GetLastIndex()
        {
            if (allowedIndices.Count > 0)
            {
                int pos = allowedIndices.IndexOf(equippedIndex);
                if (pos < 0) return allowedIndices[0];
                int prev = pos - 1;
                if (prev < 0) prev = allowedIndices.Count - 1;
                return allowedIndices[prev];
            }

            //Get last index with wrap around.
            int newIndex = equippedIndex - 1;
            if (newIndex < 0)
                newIndex = weapons.Length - 1;

            //Return.
            return newIndex;
        }

        public override int GetNextIndex()
        {
            if (allowedIndices.Count > 0)
            {
                int pos = allowedIndices.IndexOf(equippedIndex);
                if (pos < 0) return allowedIndices[0];
                int next = (pos + 1) % allowedIndices.Count;
                return allowedIndices[next];
            }

            //Get next index with wrap around.
            int newIndex = equippedIndex + 1;
            if (newIndex > weapons.Length - 1)
                newIndex = 0;

            //Return.
            return newIndex;
        }

        public override WeaponBehaviour GetEquipped() => equipped;
        public override int GetEquippedIndex() => equippedIndex;

        #endregion
    }
}