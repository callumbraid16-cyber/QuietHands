using TMPro;
using UnityEngine;

namespace QuietHands
{
    /// <summary>The hat shop beside the lobby. Touch a sign to buy a hat, then touch it again to take it off or put it on.</summary>
    public class Shop : MonoBehaviour
    {
        public static Shop Instance { get; private set; }

        /// <summary>One touch sign per hat, in the same order as the wallet's list.</summary>
        public Transform[] signs;
        public Material signUp, signDown;
        public TextMeshPro board;
        /// <summary>The ape statue shows what you are wearing.</summary>
        public GameObject[] statueHats;
        public GameObject statueLamp;
        /// <summary>Every hat in the fitting room closet. Touching one puts it on for free until you leave the room.</summary>
        public Transform[] tryOn;
        public TextMeshPro[] closetWords;
        public int Trying { get; private set; }
        const float TouchReach = .17f;
        bool[] tryDown;
        public Vector3 TryPlace(int hat) => tryOn[hat - 1].position + Vector3.up * .15f;

        TextMeshPro[] words;
        Renderer[] faces;
        bool[] down;
        RoundManager round;
        HuntGame hunt;
        float messageUntil;
        string message = "";

        public Vector3 SignPlace(int hat) => signs[hat - 1].position + signs[hat - 1].forward * .02f;
        public Vector3 SignOut(int hat) => signs[hat - 1].forward;

        void Awake() => Instance = this;
        void OnDestroy()
        {
            Wallet.Changed -= Redraw;
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            words = new TextMeshPro[signs.Length];
            faces = new Renderer[signs.Length];
            down = new bool[signs.Length];
            tryDown = new bool[tryOn.Length];
            for (var i = 0; i < signs.Length; i++)
            {
                words[i] = signs[i].GetComponentInChildren<TextMeshPro>();
                faces[i] = signs[i].Find("Face").GetComponent<Renderer>();
            }
            Wallet.Changed += Redraw;
            Redraw();
        }

        void Redraw()
        {
            for (var i = 0; i < signs.Length; i++)
            {
                var hat = Wallet.Hats[i];
                words[i].text = hat.Name + "\n" + (Wallet.Worn == i + 1 ? "WEARING" : Wallet.Owns(i + 1) ? "TOUCH TO WEAR" : hat.Price + " TOKENS");
                statueHats[i].SetActive(Wallet.Worn == i + 1);
            }
            statueLamp.SetActive(Wallet.Worn == 0);
            board.text = "<size=130%>HAT SHOP</size>\nYou have <b>" + Wallet.Tokens + "</b> tokens\n<size=70%>" + (message != "" ? message : "Play rounds to earn more") + "</size>";
            if (PlayerAvatar.Local != null) PlayerAvatar.Local.WearHat(Trying != 0 ? Trying : Wallet.Worn);
            foreach (var t in closetWords) t.text = Trying == 0 ? "TRY ANY HAT ON FOR FREE\n<size=70%>Touch a hat, then look in the mirror</size>" : Wallet.Hats[Trying - 1].Name + "\n<size=70%>" + (Wallet.Owns(Trying) ? "You own this one" : Wallet.Hats[Trying - 1].Price + " tokens in the shop") + "</size>";
        }

        void Say(string text)
        {
            message = text;
            messageUntil = Time.time + 3;
            Redraw();
        }

        void Update()
        {
            Pay();
            if (message != "" && Time.time > messageUntil) { message = ""; Redraw(); }
            var rig = PlayerRig.Instance;
            if (rig == null) return;
            Fitting(rig);
            for (var i = 0; i < signs.Length; i++)
            {
                var left = Touches(signs[i], rig.TouchPoint(true));
                var touched = left || Touches(signs[i], rig.TouchPoint(false));
                if (touched == down[i]) continue;
                down[i] = touched;
                faces[i].sharedMaterial = touched ? signDown : signUp;
                if (!touched) continue;
                PlayerRig.Buzz(left, .5f, .05f);
                var had = Wallet.Owns(i + 1);
                if (!Wallet.Choose(i + 1))
                {
                    SoundDirector.Play("lever", signs[i].position, .4f);
                    Say("You need " + (Wallet.Hats[i].Price - Wallet.Tokens) + " more tokens for that");
                }
                else
                {
                    SoundDirector.Play(had ? "button" : "card_ok", signs[i].position, .6f);
                    if (!had) Say(Wallet.Hats[i].Name + " is yours!");
                }
            }
        }

        void Fitting(PlayerRig rig)
        {
            if (!FacilityPlan.FittingRoom(rig.head.position, 0))
            {
                if (Trying == 0) return;
                Trying = 0;
                Redraw();
                return;
            }
            for (var i = 0; i < tryOn.Length; i++)
            {
                var at = TryPlace(i + 1);
                var left = (rig.Move.left.position - at).sqrMagnitude < TouchReach * TouchReach;
                var touched = left || (rig.Move.right.position - at).sqrMagnitude < TouchReach * TouchReach;
                if (touched == tryDown[i]) continue;
                tryDown[i] = touched;
                if (!touched) continue;
                Trying = Trying == i + 1 ? 0 : i + 1;
                PlayerRig.Buzz(left, .5f, .05f);
                SoundDirector.Play("button", at, .6f);
                Redraw();
            }
        }

        static bool Touches(Transform sign, Vector3 hand)
        {
            var p = sign.InverseTransformPoint(hand);
            return Mathf.Abs(p.x) < .24f && Mathf.Abs(p.y) < .12f && p.z > -.06f && p.z < .055f;
        }

        /// <summary>Tokens for playing: a few for every fuse, more for escaping or for doing well in monster mode.</summary>
        void Pay()
        {
            if (round == null && RoundManager.Instance != null)
            {
                round = RoundManager.Instance;
                round.Fuses.OnValueChanged += (was, now) => { if (now > was) Wallet.Earn(5); };
                round.Changed += phase => { if (phase == Phase.Won) Wallet.Earn(PlayerAvatar.Local != null && !PlayerAvatar.Local.Caught.Value ? 60 : 25); };
            }
            if (hunt == null && HuntGame.Instance != null)
            {
                hunt = HuntGame.Instance;
                hunt.Finished += (monster, won, caught) => Wallet.Earn(monster ? caught * 10 + (won ? 20 : 0) : won ? 40 : 10);
            }
        }
    }
}
