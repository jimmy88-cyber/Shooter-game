using UnityEngine;

namespace DominationFPS
{
    public enum Team
    {
        Neutral = 0,
        CounterTerrorist = 1, // Our team (Player + SWAT allies)
        Terrorist = 2         // Opposing team (Enemies)
    }

    public static class TeamInfo
    {
        public static readonly Color NeutralColor = new Color(0.82f, 0.84f, 0.88f, 1f);
        public static readonly Color CtColor = new Color(0.18f, 0.56f, 1.0f, 1f);
        public static readonly Color TerroristColor = new Color(0.95f, 0.24f, 0.22f, 1f);

        public static Color GetColor(Team team)
        {
            switch (team)
            {
                case Team.CounterTerrorist: return CtColor;
                case Team.Terrorist: return TerroristColor;
                default: return NeutralColor;
            }
        }

        public static string GetHexColor(Team team)
        {
            switch (team)
            {
                case Team.CounterTerrorist: return "#4DA3FF";
                case Team.Terrorist: return "#FF4D47";
                default: return "#D4D8DE";
            }
        }

        public static string GetName(Team team)
        {
            switch (team)
            {
                case Team.CounterTerrorist: return "COUNTER-TERRORISTS";
                case Team.Terrorist: return "TERRORISTS";
                default: return "NEUTRAL";
            }
        }

        public static string GetShortName(Team team)
        {
            switch (team)
            {
                case Team.CounterTerrorist: return "CT";
                case Team.Terrorist: return "T";
                default: return "NEU";
            }
        }

        public static Team GetOpposite(Team team)
        {
            if (team == Team.CounterTerrorist) return Team.Terrorist;
            if (team == Team.Terrorist) return Team.CounterTerrorist;
            return Team.Neutral;
        }
    }

    public interface ICombatant
    {
        Team Team { get; }
        string DisplayName { get; }
        bool IsAlive { get; }
        bool IsPlayer { get; }
        Transform Transform { get; }
        Vector3 AimPoint { get; }
        Vector3 EyePoint { get; }
        void TakeDamage(float amount, Team attackerTeam, string attackerName, string weaponName, bool isHeadshot, Vector3 impulse, Vector3 hitPoint);
    }

    public struct KillFeedEntry
    {
        public Team KillerTeam;
        public string KillerName;
        public Team VictimTeam;
        public string VictimName;
        public string WeaponName;
        public bool IsHeadshot;
        public float Timestamp;
    }
}
