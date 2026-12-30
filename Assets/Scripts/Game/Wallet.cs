using System;
using UnityEngine;

namespace QuietHands
{
    /// <summary>Tokens earned by playing, and the hats bought with them. Kept on this headset. No real money is involved.</summary>
    public static class Wallet
    {
        public struct Hat { public string Name, Part; public int Price; }

        /// <summary>Number 0 means no hat, so the first hat here is number 1.</summary>
        public static readonly Hat[] Hats =
        {
            new Hat { Name = "PARTY HAT", Part = "HatParty", Price = 30 }, new Hat { Name = "SANTA HAT", Part = "HatSanta", Price = 50 },
            new Hat { Name = "HARD HAT", Part = "HatHard", Price = 80 }, new Hat { Name = "ANTLERS", Part = "HatAntlers", Price = 100 },
            new Hat { Name = "TOP HAT", Part = "HatTop", Price = 150 }, new Hat { Name = "CROWN", Part = "HatCrown", Price = 300 },
            new Hat { Name = "BEANIE", Part = "HatBeanie", Price = 40 }, new Hat { Name = "COWBOY HAT", Part = "HatCowboy", Price = 120 },
            new Hat { Name = "WIZARD HAT", Part = "HatWizard", Price = 180 }, new Hat { Name = "PUMPKIN", Part = "HatPumpkin", Price = 200 },
            new Hat { Name = "VIKING HELMET", Part = "HatViking", Price = 220 }, new Hat { Name = "HALO", Part = "HatHalo", Price = 400 }
        };

        public static event Action Changed;
        const string TokenKey = "qh.tokens", OwnKey = "qh.hats", WearKey = "qh.hat";

        public static int Tokens { get => PlayerPrefs.GetInt(TokenKey, 50); private set => PlayerPrefs.SetInt(TokenKey, Mathf.Max(0, value)); }
        public static bool Owns(int hat) => hat == 0 || (PlayerPrefs.GetInt(OwnKey, 0) & (1 << hat)) != 0;
        public static int Worn { get { var h = PlayerPrefs.GetInt(WearKey, 0); return h > 0 && h <= Hats.Length && Owns(h) ? h : 0; } }

        public static void Earn(int amount)
        {
            if (amount <= 0) return;
            Tokens += amount;
            Save();
        }

        /// <summary>Buys a hat that is not owned yet and puts it on, or puts on or takes off one that is. False means too few tokens.</summary>
        public static bool Choose(int hat)
        {
            if (!Owns(hat))
            {
                var price = Hats[hat - 1].Price;
                if (Tokens < price) return false;
                Tokens -= price;
                PlayerPrefs.SetInt(OwnKey, PlayerPrefs.GetInt(OwnKey, 0) | (1 << hat));
                PlayerPrefs.SetInt(WearKey, hat);
            }
            else PlayerPrefs.SetInt(WearKey, Worn == hat ? 0 : hat);
            Save();
            return true;
        }

        static void Save()
        {
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>For tests: remembers and puts back what the player really has.</summary>
        public static int[] Snapshot() => new[] { Tokens, PlayerPrefs.GetInt(OwnKey, 0), PlayerPrefs.GetInt(WearKey, 0) };
        public static void Restore(int[] s)
        {
            PlayerPrefs.SetInt(TokenKey, s[0]);
            PlayerPrefs.SetInt(OwnKey, s[1]);
            PlayerPrefs.SetInt(WearKey, s[2]);
            Save();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Changed = null;
    }
}
