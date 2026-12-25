using UnityEngine;
using UnityEngine.UI;

namespace Riftbound
{
    // Reuse the labels for both players. Each impact stays at the point where it landed.
    internal sealed class HitNumbers
    {
        private sealed class Pop
        {
            public RectTransform Root;
            public Text Damage, Chain;
            public CanvasGroup Fade;
            public Vector3 Origin;
            public float Born, Side, Size, Lift;
            public bool Active;
        }

        private readonly Pop[] pool = new Pop[12];
        private readonly RectTransform layer;
        private readonly int[] hp = new int[4], hits = new int[4];
        private int next, round = -1;
        private readonly Text[] tags=new Text[4];
        private readonly Image mist;

        public HitNumbers(RectTransform canvas, DuelUiStyle style)
        {
            layer = DuelUiStyle.Frame(canvas, "Combat numbers", new Rect());
            layer.anchorMax = Vector2.one;
            layer.anchorMin = Vector2.zero;
            layer.pivot = Vector2.one * 0.5f;
            mist=DuelUiStyle.Panel(layer,new Rect(0,0,0,0),new Color(0.89f,0.95f,1,0.76f));
            mist.rectTransform.anchorMin=Vector2.zero; mist.rectTransform.anchorMax=Vector2.one;
            mist.enabled=false;
            for(int i=0;i<4;i++)
            {
                tags[i]=Label(style,layer,0,38,15);
                tags[i].rectTransform.anchorMin=tags[i].rectTransform.anchorMax=tags[i].rectTransform.pivot=new Vector2(0.5f,0.5f);
                tags[i].rectTransform.sizeDelta=new Vector2(275,48);
            }
            for (int i = 0; i < pool.Length; i++)
            {
                var root = DuelUiStyle.Frame(layer, "Impact", new Rect(0, 0, 170, 86));
                root.anchorMin = root.anchorMax = root.pivot = Vector2.one * 0.5f;
                var pop = pool[i] = new Pop { Root = root, Fade = root.gameObject.AddComponent<CanvasGroup>() };
                pop.Damage = Label(style, root, 0, 58, 44);
                pop.Chain = Label(style, root, 54, 28, 19);
                pop.Chain.color = new Color32(255, 213, 86, 255);
                root.gameObject.SetActive(false);
            }
        }

        private static Text Label(DuelUiStyle style, Transform root, int y, int height, int size)
        {
            var text = style.Label(root, new Rect(0, y, 170, height), "", size);
            text.alignment = TextAnchor.MiddleCenter;
            text.fontStyle = FontStyle.BoldAndItalic;
            var edge = text.gameObject.AddComponent<Outline>();
            edge.effectDistance = new Vector2(2, -2);
            edge.effectColor = new Color32(21, 12, 33, 240);
            return text;
        }

        public void Reset()
        {
            if (round == -1) return;
            round = -1;
            mist.enabled=false;
            foreach(var tag in tags) tag.text=string.Empty;
            foreach (var pop in pool)
            {
                pop.Active = false;
                pop.Root.gameObject.SetActive(false);
            }
        }

        public void Show(DuelSnapshot state, int seat, Camera camera, DuelArena arena, bool visible)
        {
            if (round != state.Round) Reset();
            if (layer.gameObject.activeSelf != visible) layer.gameObject.SetActive(visible);
            var self=state.FighterAt(seat);
            mist.enabled=self.Element.Has(Effect.Blind);
            for (int i = 0; i < state.Count; i++)
            {
                var fighter = state.FighterAt(i);
                var fx=fighter.Element;
                var screen=camera.WorldToViewportPoint(arena.LocalPosition(i)+Vector3.up*2.12f);
                var tag=tags[i];
                bool locked=i==self.Element.Target && self.Element.Has(Effect.Locked);
                tag.color=locked?DuelUiStyle.Gold:Color.white;
                tag.text=screen.z<=0?"":(locked?"[ + ]  ":"")+(state.Count==4?$"P{i+1}  ":"")+
                    (fx.Has(Effect.Burn)?"* BURN  ":"")+(fx.Has(Effect.Frozen)?"# ICE  ":"")+
                    (fx.Has(Effect.Shock)?"! SHOCK  ":"")+(fx.Has(Effect.Slow)?"v SLOW  ":"")+
                    (fx.Has(Effect.Wet)?"WET  ":"")+(fx.Has(Effect.Down)?"DOWN":"");
                tag.rectTransform.anchoredPosition=Vector2.Scale(new Vector2(screen.x-0.5f,screen.y-0.5f),layer.rect.size);
                int damage = hp[i] - fighter.Health;
                if (visible && round == state.Round && fighter.HitsTaken > hits[i] && damage > 0)
                {
                    var pop = pool[next++ % pool.Length];
                    pop.Active = true;
                    pop.Born = Time.unscaledTime;
                    pop.Origin = arena.LocalPosition(i) + Vector3.up * 2.04f;
                    pop.Side = i == seat ? -1 : 1;
                    pop.Lift = 0;
                    foreach (var older in pool)
                        if (older != pop && older.Active && older.Side == pop.Side)
                            older.Lift += 64;
                    pop.Size = damage >= 55 ? 1.22f : 1f;
                    pop.Damage.text = "-" + damage;
                    pop.Damage.color = i == seat ? new Color32(255, 103, 91, 255) :
                        damage >= 55 ? new Color32(255, 190, 47, 255) : Color.white;
                    pop.Chain.text = fighter.LastHitCombo > 1 ? fighter.LastHitCombo + "x COMBO" : "";
                    pop.Root.SetAsLastSibling();
                    pop.Root.localRotation = Quaternion.Euler(0, 0, pop.Side * 6);
                    layer.SetAsLastSibling();
                }
                hp[i] = fighter.Health;
                hits[i] = fighter.HitsTaken;
            }
            round = state.Round;
            if (!visible) return;
            var area = layer.rect.size;
            foreach (var pop in pool)
            {
                if (!pop.Active) continue;
                float t = (Time.unscaledTime - pop.Born) / 0.94f;
                pop.Active = t < 1;
                var point = camera.WorldToViewportPoint(pop.Origin);
                bool draw = pop.Active && point.z > 0 && point.x >= 0 && point.x <= 1;
                if (pop.Root.gameObject.activeSelf != draw) pop.Root.gameObject.SetActive(draw);
                if (!draw) continue;
                float rise = 1 - (1 - t) * (1 - t);
                float x = (point.x - 0.5f) * area.x + pop.Side * (70 + 42 * rise);
                float y = (point.y - 0.5f) * area.y + 12 + 68 * rise + pop.Lift;
                pop.Root.anchoredPosition = new Vector2(Mathf.Clamp(x, 76 - area.x / 2, area.x / 2 - 76),
                    Mathf.Clamp(y, 60 - area.y / 2, area.y / 2 - 110));
                pop.Root.localScale = Vector3.one * pop.Size * (1 + 0.42f * Mathf.Exp(-13 * t));
                pop.Fade.alpha = (pop.Lift > 0 ? 0.55f : 1f) * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.55f, 1, t)));
            }
        }
    }
}
