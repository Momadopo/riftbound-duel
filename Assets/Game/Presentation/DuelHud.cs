using UnityEngine;
using UnityEngine.UI;

namespace Riftbound
{
    internal sealed class DuelHud
    {
        private readonly Text clock;
        public static string Binding(Element type,int slot,bool pad) => (pad?padKeys:keys)[slot]+"    "+names[(int)type,slot];
        private static readonly string[,] names={
            {"Orb","Ice guard","Smash","Heal","Whip","Chill","Avatar"},
            {"Fireball","Barrier","Burst","Dash","Wall","Embers","Avatar"},
            {"Boulder","Armor","Slam","Lift","Wall","Pillar","Avatar"},
            {"Air shot","Gust","Push","Flight","Tornado","Dash","Avatar"},
            {"Bolt","Field","Chain","Blink","Charge","Trap","Avatar"}
        };
        private static readonly string[] keys={"F","R","T","Z","X","C","V"};
        private static readonly string[] padKeys={"R2","Down","L2+Sq","L2+X","L2+Tri","L2+O","L2+R1"};
        private readonly Text center;
        private readonly Text combo;
        private readonly RectTransform intro;
        private readonly RectTransform progress;
        private readonly Text callout;
        private readonly Text binding;
        private readonly Text controllerNotice;
        private readonly Text[] namesBySeat=new Text[4], badges=new Text[4], health=new Text[4];
        private readonly RectTransform[] cards=new RectTransform[4];
        private readonly float[] trail=new float[4];
        private readonly int[] lastHp=new int[4];
        private readonly float[] damageTime=new float[4];
        private static readonly Material[] glass=new Material[5];
        private static readonly int Fill=Shader.PropertyToID("_Fill"), Trail=Shader.PropertyToID("_Trail");

        private readonly bool solo;

        public DuelHud(Transform parent, DuelUiStyle style, bool solo)
        {
            this.solo = solo;
            for(int i=0;i<4;i++) AddHealth(parent,style,i);
            Surface(parent,new Rect(582,28,116,54),4,new Color32(184,209,242,255));
            clock = style.Label(parent, new Rect(581, 28, 118, 55), string.Empty, 29);
            clock.alignment = TextAnchor.MiddleCenter;
            clock.fontStyle = FontStyle.Bold;
            intro = DuelUiStyle.Frame(parent, "Round intro", new Rect(490, 115, 300, 123));
            DuelUiStyle.Panel(intro, new Rect(0, 0, 300, 120), new Color32(9, 15, 27, 217));
            callout = style.Label(intro, new Rect(0, 9, 300, 24), string.Empty, 16);
            callout.alignment = TextAnchor.MiddleCenter;
            callout.color = DuelUiStyle.Gold;
            progress = DuelUiStyle.Panel(intro, new Rect(0, 118, 300, 4), DuelUiStyle.Gold).rectTransform;
            center = style.Label(intro, new Rect(0, 28, 300, 88), string.Empty, 64);
            center.alignment = TextAnchor.MiddleCenter;
            center.fontStyle = FontStyle.Bold;
            DuelUiStyle.Panel(parent, new Rect(637, 350, 6, 6), DuelUiStyle.Light);
            DuelUiStyle.Panel(parent, new Rect(32, 637, 390, 51), DuelUiStyle.Ink);
            binding = style.Label(parent, new Rect(46, 637, 360, 51), string.Empty, 20);
            combo = style.Label(parent, new Rect(35, 587, 540, 42), string.Empty, 22);
            combo.color = DuelUiStyle.Gold;
            combo.fontStyle = FontStyle.Bold;
            combo.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -2);
            controllerNotice = style.Label(parent, new Rect(450, 639, 790, 44), string.Empty, 17);
            controllerNotice.alignment = TextAnchor.MiddleRight;
        }

        public void Refresh(DuelSnapshot snapshot, int seat, bool usesPad, string notice)
        {
            for (int player=0; player<cards.Length; player++)
            {
                cards[player].gameObject.SetActive(player<snapshot.Count);
                if(player<snapshot.Count) SetHealth(snapshot.FighterAt(player),player,seat);
            }

            float clockLeft = (float)snapshot.PhaseTicks / DuelRules.TicksPerSecond;
            int seconds = snapshot.Phase == DuelPhase.Countdown ? DuelRules.RoundSeconds : Mathf.CeilToInt(clockLeft);
            clock.text = $"{seconds / 60:0}:{seconds % 60:00}";
            RefreshIntro(snapshot);
            var local = snapshot.FighterAt(seat);

            string key = usesPad ? "R1 / RB" : "Q";
            combo.text = local.Chain == 0 ? string.Empty : local.FollowUp != Link.None
                ? FightingStyles.Name(local.Hero, local.FollowUp).ToUpperInvariant()
                : $"CHAIN  {local.Chain} / 3    {local.Style.ToString().ToUpperInvariant()}";
            string cooldown = local.SkillTicks > 0 ? $"{Mathf.CeilToInt((float)local.SkillTicks / DuelRules.TicksPerSecond)}s" : "Ready";
            binding.text = $"[{key}]  {Ability(local.Hero)}   ·   {cooldown}";
            controllerNotice.text = notice != string.Empty ? notice :
                usesPad ? "L1 / LB   Run     •     Cross / A   Jump x2     •     Square / X   Light     •     Triangle / Y   Heavy" :
                "Shift   Run     •     Space   Jump x2     •     Ctrl   Dodge     •     Left / Right click   Attack";
        }

        private void RefreshIntro(DuelSnapshot state)
        {
            bool counting = state.Phase == DuelPhase.Countdown;
            int ticks = counting ? state.PhaseTicks : state.PhaseTicks - DuelRules.RoundTicks + 33;
            intro.gameObject.SetActive(ticks > 0);
            if (ticks <= 0) return;
            int beat = (ticks - 1) / DuelRules.TicksPerSecond + 1;
            float fraction = counting ? ((ticks - 1) % DuelRules.TicksPerSecond + 1) / 60f : ticks / 33f;
            callout.text = counting ? $"ROUND   {state.Round}     /     GET READY" : "GATE OF THE RIFT";
            center.text = counting ? beat.ToString() : "FIGHT";
            center.fontSize = (counting ? 61 : 50) + Mathf.RoundToInt(11f * Mathf.Pow(fraction, 5));
            center.color = counting ? DuelUiStyle.Light : DuelUiStyle.Gold;
            progress.sizeDelta = new Vector2(300 * fraction, 4);
            progress.anchoredPosition = new Vector2(150 * (1 - fraction), -118);
        }

        private static readonly string[] Names = { "Gravity Hero", "Malik", "Noura", "Layla", "Echo Wraith", "Mirror Mimic" };
        private static readonly string[] Skills = { "Earth Pulse", "Lightning Pulse", "Water Pulse", "Fire Pulse", "Air Pulse" };
        public static string HeroName(Hero hero) => Names[(int)hero];
        public static string Ability(Hero hero) => Skills[(int)hero];

        private static void Surface(Transform parent,Rect box,int slot,Color accent)
        {
            if(!glass[slot])
            {
                glass[slot]=new Material(Resources.Load<Shader>("DuelGlass")) { hideFlags=HideFlags.HideAndDontSave };
                glass[slot].SetColor("_Accent",accent);
                glass[slot].SetFloat("_Clock",slot==4?1:0);
            }
            var area=new Rect(box.x-8,box.y-8,box.width+16,box.height+16);
            var surface=DuelUiStyle.Frame(parent,"Glass",area).gameObject.AddComponent<RawImage>();
            surface.raycastTarget=false;
            surface.material=glass[slot];
        }

        private void AddHealth(Transform parent,DuelUiStyle style,int seat)
        {
            bool left=(seat&1)==0;
            var card=cards[seat]=DuelUiStyle.Frame(parent,"Vitals P"+(seat+1),
                new Rect(left?32:896,seat<2?23:109,352,76));
            var accent=left?new Color32(68,239,219,255):new Color32(255,187,76,255);
            Surface(card,new Rect(0,0,352,76),seat,accent);
            Text Label(Rect rect,int size,TextAnchor alignment,Color color)
            {
                var text=style.Label(card,rect,"",size);
                text.fontStyle=FontStyle.Bold;
                text.alignment=alignment;
                text.color=color;
                var shadow=text.gameObject.AddComponent<Shadow>();
                shadow.effectColor=new Color(0,0.04f,0.1f,0.6f);
                shadow.effectDistance=new Vector2(0,-1);
                return text;
            }
            badges[seat]=Label(new Rect(17,12,48,26),12,TextAnchor.MiddleCenter,accent);
            namesBySeat[seat]=Label(new Rect(76,9,160,32),19,TextAnchor.MiddleLeft,Color.white);
            health[seat]=Label(new Rect(235,8,70,34),22,TextAnchor.MiddleRight,Color.white);
            Label(new Rect(309,12,25,30),12,TextAnchor.MiddleRight,accent).text="HP";
            lastHp[seat]=-1;
        }

        private void SetHealth(FighterSnapshot fighter,int seat,int localSeat)
        {
            badges[seat].text=seat==localSeat?"YOU":solo?"CPU":"P"+(seat+1);
            namesBySeat[seat].text=HeroName(fighter.Hero);
            float fraction=Mathf.Clamp01((float)fighter.Health/DuelRules.MaxHealth);
            if(lastHp[seat]!=fighter.Health)
            {
                if(lastHp[seat]>fighter.Health) damageTime[seat]=Time.unscaledTime;
                else trail[seat]=fraction;
                lastHp[seat]=fighter.Health;
                health[seat].text=fighter.Health.ToString();
                glass[seat].SetFloat(Fill,fraction);
            }
            if(Time.unscaledTime-damageTime[seat]>0.16f)
                trail[seat]=Mathf.MoveTowards(trail[seat],fraction,0.55f*Time.unscaledDeltaTime);
            glass[seat].SetFloat(Trail,trail[seat]);
        }
    }
}
