using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Riftbound
{
    internal enum DuelPage { Home, Friend, Host, Join, Connecting, Lobby, Fight, Pause, Settings, Results }

    internal sealed class DuelMenus
    {
        private readonly DuelUiStyle style = new DuelUiStyle();
        private readonly LanDuelSession session;
        private readonly RectTransform canvas;
        public readonly HitNumbers Numbers;
        private readonly EventSystem events;
        private readonly Action<DuelPage> navigate;
        private readonly Texture arenaArt = Resources.Load<Texture2D>("RiftGate");
        private RawImage backdrop;
        private readonly Text[] playerPicks = new Text[2];
        private RectTransform screen;
        private Text notice;
        private Text readyStatus;
        private Text moves, modeText, skinText;
        private readonly Text[] kit = new Text[8];
        private Button start;
        private DuelHud hud;
        private EndpointMenu endpoint;
        private DuelPage? shown;
        private string joinAddress = string.Empty;
        private string joinPort = LanAddress.DefaultPort.ToString();
        private string hostPort = LanAddress.DefaultPort.ToString();

        public DuelMenus(Transform parent, LanDuelSession session, Action<DuelPage> navigate)
        {
            this.session = session;
            this.navigate = navigate;
            events = new GameObject("UI navigation", typeof(EventSystem), typeof(InputSystemUIInputModule))
                .GetComponent<EventSystem>();
            events.transform.SetParent(parent);
            canvas = CreateCanvas(parent);
            Numbers = new HitNumbers(canvas, style);
        }

        public void Show(DuelPage page)
        {
            if (shown == page)
                return;

            CloseCurrentPage();
            shown = page;
            screen = DuelUiStyle.Frame(canvas, page.ToString(), new Rect(0, 0, 1280, 720));
            screen.anchorMin = screen.anchorMax = new Vector2(0.5f, 0.5f);
            screen.anchoredPosition = new Vector2(-640, 360);
            switch (page)
            {
                case DuelPage.Home: Home(); break;
                case DuelPage.Friend: Friend(); break;
                case DuelPage.Host:
                case DuelPage.Join: Endpoint(page); break;
                case DuelPage.Connecting: Connecting(); break;
                case DuelPage.Lobby: Lobby(); break;
                case DuelPage.Fight: hud = new DuelHud(screen, style, session.IsSolo); break;
                case DuelPage.Pause: Pause(); break;
                case DuelPage.Settings: Settings(); break;
                case DuelPage.Results: Results(); break;
            }
        }

        public void Refresh(DuelSnapshot snapshot, bool usesPad, string controllerNotice)
        {
            hud?.Refresh(snapshot, session.Seat, usesPad, controllerNotice);
            endpoint?.Refresh();
            if (notice != null)
                notice.text = session.Notice;

            if (shown == DuelPage.Lobby)
                RefreshLobby(snapshot, usesPad);
            if (shown == DuelPage.Results && !session.IsSolo)
                readyStatus.text = (snapshot.RematchMask & (1 << session.Seat)) != 0
                    ? "Rematch requested. Waiting for other players." : "Everyone must vote for a rematch.";
        }

        public void Dispose()
        {
            endpoint?.Dispose();
        }

        private void Home()
        {
            SideBackdrop();
            var title = style.Label(screen, new Rect(66, 125, 520, 96), "RIFTBOUND", 72);
            title.fontStyle = FontStyle.Bold;
            title.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(1, -3);
            DuelUiStyle.Panel(screen, new Rect(74, 239, 135, 2), DuelUiStyle.Gold);
            var subtitle = style.Label(screen, new Rect(210, 217, 151, 44), "D U E L", 25);
            subtitle.color = DuelUiStyle.Gold;
            subtitle.alignment = TextAnchor.MiddleCenter;
            DuelUiStyle.Panel(screen, new Rect(362, 239, 135, 2), DuelUiStyle.Gold);
            Focus(ModeButton(300, "Play vs Computer", "OFFLINE", session.PlayComputer));
            ModeButton(376, "Play on LAN", "SAME WI-FI", () => navigate(DuelPage.Friend));
            style.Button(screen, new Rect(74, 462, 242, 48), "Settings & controls", () => navigate(DuelPage.Settings));
            style.Button(screen, new Rect(328, 462, 169, 48), "Quit", () => Application.Quit());
            notice = style.Label(screen, new Rect(74, 524, 440, 90), string.Empty, 18);
        }

        private Button ModeButton(float top, string name, string mode, Action open)
        {
            var button = style.Button(screen, new Rect(74, top, 423, 66), name, open);
            button.image.color = new Color32(21, 35, 52, 244);
            var label = button.GetComponentInChildren<Text>();
            label.rectTransform.anchoredPosition = new Vector2(25, 0);
            label.alignment = TextAnchor.MiddleLeft;
            label.fontSize = 23;
            DuelUiStyle.Panel(button.transform, new Rect(0, 0, 4, 66), DuelUiStyle.Gold);
            var detail = style.Label(button.transform, new Rect(290, 0, 110, 66), mode, 14);
            detail.alignment = TextAnchor.MiddleRight;
            detail.color = DuelUiStyle.Gold;
            return button;
        }

        private void Friend()
        {
            SideBackdrop();
            style.Label(screen, new Rect(70, 154, 560, 75), "Play on LAN", 47).fontStyle = FontStyle.Bold;
            style.Label(screen, new Rect(74, 232, 454, 66),
                "Connect 2–4 PCs to the same network. One player hosts and everyone else joins.", 20);
            Focus(ModeButton(324, "Host a match", "HOST", () => navigate(DuelPage.Host)));
            ModeButton(406, "Join via IPv4", "GUEST", () => navigate(DuelPage.Join));
            style.Button(screen, new Rect(74, 504, 134, 44), "Back", () => navigate(DuelPage.Home));
        }

        private void Endpoint(DuelPage page)
        {
            SideBackdrop();
            string port = page == DuelPage.Host ? hostPort : joinPort;
            endpoint = new EndpointMenu(screen, style, session,
                (page, () => navigate(DuelPage.Friend), joinAddress, port));
            Focus(endpoint.FirstFocus);
        }

        private void Connecting()
        {
            SideBackdrop();
            style.Label(screen, new Rect(72, 181, 460, 76), "Joining the duel", 47).fontStyle = FontStyle.Bold;
            notice = style.Label(screen, new Rect(72, 274, 420, 84), string.Empty, 19);
            Focus(style.Button(screen, new Rect(72, 396, 315, 52), "Cancel", session.Leave));
        }

        private void Lobby()
        {
            SideBackdrop();
            backdrop.color = new Color32(78, 92, 113, 255);
            style.Label(screen, new Rect(76, 38, 900, 64), "Choose your fighter", 46).fontStyle = FontStyle.Bold;
            notice = style.Label(screen, new Rect(78, 102, 1130, 38), string.Empty, 19);
            notice.color = DuelUiStyle.Muted;
            for (int i = 0; i < DuelRules.HeroCount; i++)
            {
                var card = HeroCard((Hero)i);
                if (i == (int)session.Snapshot.FighterAt(session.Seat).Hero)
                    Focus(card);
            }
            DuelUiStyle.Panel(screen,new Rect(1025,154,175,253),DuelUiStyle.Ink);
            for(int i=0;i<8;i++)
            {
                kit[i]=style.Label(screen,new Rect(1037,160+30*i,157,30),"",i==0?18:16);
                if(i==0) { kit[i].color=DuelUiStyle.Gold; kit[i].fontStyle=FontStyle.Bold; }
            }
            skinText=style.Button(screen,new Rect(1025,415,175,51),"Skin",()=>
                session.Skin((byte)((session.Snapshot.FighterAt(session.Seat).Element.Skin+1)%3))).GetComponentInChildren<Text>();
            if(session.IsHost && !session.IsSolo)
                modeText=style.Button(screen,new Rect(500,596,266,50),"Mode",()=>
                    session.Configure((byte)((session.Snapshot.Connected&12)!=0 ? session.Snapshot.Mode^2 : (session.Snapshot.Mode+1)%4))).GetComponentInChildren<Text>();
            playerPicks[0] = style.Label(screen, new Rect(80, 485, 540, 37), string.Empty, 21);
            playerPicks[0].color = DuelArena.PlayerOne;
            playerPicks[1] = style.Label(screen, new Rect(651, 485, 550, 37), string.Empty, 21);
            playerPicks[1].color = DuelArena.PlayerTwo;
            moves = style.Label(screen, new Rect(82, 522, 1120, 31), string.Empty, 18);
            moves.color = DuelUiStyle.Gold;
            readyStatus = style.Label(screen, new Rect(82, 553, 1100, 36), string.Empty, 17);
            LobbyButtons();
        }

        private void LobbyButtons()
        {
            if (session.IsSolo)
                style.Button(screen, new Rect(80, 596, 253, 54), "Start duel", session.Begin);
            else
            {
                style.Button(screen, new Rect(80, 596, 190, 50), "Ready / Unready", session.Ready);
                if (session.IsHost)
                    start = style.Button(screen, new Rect(282, 596, 184, 50), "Start duel", session.Begin);
            }
            style.Button(screen, new Rect(1004, 596, 195, 50), session.IsSolo ? "Back" : "Leave room", session.Leave);
        }

        private Button HeroCard(Hero hero)
        {
            var card = style.Button(screen, new Rect(80 + (int)hero * 189, 154, 175, 312), string.Empty, () => session.Select(hero));
            var page = card.transform;
            DuelUiStyle.Panel(page, new Rect(5, 5, 165, 210), new Color32(15, 22, 34, 255));
            DuelUiStyle.Art(page, new Rect(5, 5, 165, 210), Resources.Load<Texture2D>("Fighters/Cards/" + hero) ?? TurnaroundMesh.Portrait(hero), new Rect(0, 0, 1, 1));
            DuelUiStyle.Panel(page, new Rect(5, 212, 165, 3), DuelArena.HeroAccent(hero));
            var name = style.Label(page, new Rect(3, 226, 169, 34), DuelHud.HeroName(hero), 21);
            name.fontStyle = FontStyle.Bold;
            name.alignment = TextAnchor.MiddleCenter;
            var ability = style.Label(page, new Rect(2, 262, 171, 32), DuelRules.Power(hero).ToString(), 18);
            ability.color = DuelUiStyle.Gold;
            ability.alignment = TextAnchor.MiddleCenter;
            return card;
        }

        private void Pause()
        {
            Modal(session.IsSolo ? "Paused" : "Duel menu",
                session.IsSolo ? "Resume when you're ready." : "The round continues while this menu is open.");
            Focus(style.Button(screen, new Rect(450, 320, 380, 44), "Resume", () => navigate(DuelPage.Fight)));
            style.Button(screen, new Rect(450, 382, 380, 44), "Settings & controls", () => navigate(DuelPage.Settings));
            style.Button(screen, new Rect(450, 444, 380, 44), "Leave match", session.Leave);
        }

        private void Results()
        {
            var snapshot = session.Snapshot;
            string title = snapshot.Outcome == DuelOutcome.Draw ? "Draw" :
                snapshot.Outcome == DuelOutcome.PlayerOne ? "Player 1 wins" : "Player 2 wins";
            if (session.IsSolo && snapshot.Outcome != DuelOutcome.Draw)
                title = snapshot.Outcome == DuelOutcome.PlayerOne ? "You win" : "Computer wins";
            if(snapshot.Count==4) title=title.Replace("Player","Team");
            Modal(title, $"{snapshot.PlayerOne.Health+snapshot.PlayerThree.Health} HP  /  {snapshot.PlayerTwo.Health+snapshot.PlayerFour.Health} HP");
            if(snapshot.Ladder is int[] scores)
            {
                DuelUiStyle.Panel(screen,new Rect(938,162,308,411),DuelUiStyle.Ink);
                style.Label(screen,new Rect(960,186,272,36),"HOST LEADERBOARD",21).color=DuelUiStyle.Gold;
                for(int i=1;i<=5 && scores[i*2]!=0;i++)
                    style.Label(screen,new Rect(960,200+i*44,272,38),$"{i}     #{scores[i*2]}      {scores[i*2+1]} Elo",19);
                style.Label(screen,new Rect(960,492,272,46),$"You   #{scores[0]}    {scores[1]} Elo",18).color=DuelUiStyle.Gold;
            }
            Focus(style.Button(screen, new Rect(450, 366, 380, 50),
                session.IsSolo ? "Play again" : "Rematch / Cancel vote", session.Rematch));
            style.Button(screen, new Rect(450, 428, 380, 50), "Leave match", session.Leave);
            readyStatus = style.Label(screen, new Rect(400, 491, 480, 35), string.Empty, 16);
            readyStatus.alignment = TextAnchor.MiddleCenter;
        }

        private static string ModeName(byte mode) => mode switch
        {
            1=>"Teams   2v2",2=>"Ranked   1v1",3=>"Ranked   2v2",_=>"Casual   1v1"
        };

        private void RefreshLobby(DuelSnapshot snapshot, bool usesPad)
        {
            var mine=snapshot.FighterAt(session.Seat);
            Hero hero = mine.Hero;
            kit[0].text=mine.Element.Type.ToString().ToUpperInvariant();
            for(int i=0;i<7;i++) kit[i+1].text=DuelHud.Binding(mine.Element.Type,i,usesPad);
            skinText.text=mine.Element.Skin==0?"Skin   /   Original":mine.Element.Skin==1?"Skin   /   Frost":"Skin   /   Ember";
            if(modeText!=null) modeText.text=ModeName(snapshot.Mode);
            if(!session.IsSolo) notice.text=$"{ModeName(snapshot.Mode)}    ·    Your seat   P{session.Seat+1}    ·    {session.Notice}";
            string keys = usesPad ? "Square then " : "Left click then ";
            moves.text = FightingStyles.Style(hero) + "    /    " + keys +
                (usesPad ? "Cross" : "Space") + "  " + FightingStyles.Name(hero, Link.Rise) + "     ·     " +
                (usesPad ? "Triangle" : "Right click") + "  " + FightingStyles.Name(hero, Link.Force) + "     ·     " +
                (usesPad ? "Circle" : "Ctrl") + "  " + FightingStyles.Name(hero, Link.Slip);
            if (session.IsSolo)
            {
                playerPicks[0].text = $"YOU    /    {DuelHud.HeroName(snapshot.PlayerOne.Hero)}    ·    {mine.Element.Type}";
                playerPicks[1].text = "CPU    /    Random opponent";
                readyStatus.text = usesPad
                    ? "L1 / R1   Pick fighter     /     Options   Start duel     /     Circle   Back"
                    : "Shift   Run     /     Space   Jump x2     /     Ctrl   Dodge     /     Mouse   Light & Heavy     /     Q   Skill";
                return;
            }
            for (int seat = 0; seat < 2; seat++)
            {
                string marker = seat == 0 ? "P1" : "P2";
                if(snapshot.Count==4)
                {
                    string TeamMember(int n) => (snapshot.Connected & (1<<n))==0 ? $"P{n+1} open" :
                        $"P{n+1} {snapshot.FighterAt(n).Hero} / {snapshot.FighterAt(n).Element.Type} {((snapshot.ReadyMask & (1<<n))!=0?"✓":"")}";
                    playerPicks[seat].fontSize=16;
                    playerPicks[seat].text=TeamMember(seat)+"    +    "+TeamMember(seat+2);
                    continue;
                }
                playerPicks[seat].fontSize=19;
                bool ready = (snapshot.ReadyMask & (1 << seat)) != 0;
                string selection = $"{DuelHud.HeroName(snapshot.FighterAt(seat).Hero)} / {snapshot.FighterAt(seat).Element.Type}  ·  {(ready ? "Ready" : "Picking")}";
                playerPicks[seat].text = $"{marker}  {(seat == 1 && !session.BothConnected ? "Waiting to join" : selection)}";
            }
            if (start != null)
                start.interactable = session.BothConnected && snapshot.ReadyMask == snapshot.Full;
            readyStatus.text = "L1 / R1 changes pick   ·   Options toggles Ready   ·   Cross confirms";
        }

        private void Modal(string title, string detail)
        {
            DuelUiStyle.Panel(screen, new Rect(0, 0, 1280, 720), new Color32(12, 16, 24, 165));
            DuelUiStyle.Panel(screen, new Rect(371, 162, 538, 411), DuelUiStyle.Ink);
            var heading = style.Label(screen, new Rect(403, 193, 474, 86), title, 46);
            heading.fontStyle = FontStyle.Bold;
            heading.alignment = TextAnchor.MiddleCenter;
            var subtitle = style.Label(screen, new Rect(403, 274, 474, 38), detail, 20);
            subtitle.alignment = TextAnchor.MiddleCenter;
            subtitle.color = DuelUiStyle.Muted;
        }

        private void SideBackdrop()
        {
            var frame = DuelUiStyle.Frame(canvas, "Gate of the Rift", new Rect(0, 0, 1280, 720));
            frame.SetAsFirstSibling();
            frame.pivot = new Vector2(0.5f, 0.5f);
            backdrop = frame.gameObject.AddComponent<RawImage>();
            backdrop.raycastTarget = false;
            backdrop.texture = arenaArt;
            var fit = frame.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectRatio = (float)arenaArt.width / arenaArt.height;
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        }

        private void CloseCurrentPage()
        {
            events.SetSelectedGameObject(null);
            RememberEndpoint();
            if (backdrop != null)
            {
                UnityEngine.Object.Destroy(backdrop.gameObject);
                backdrop = null;
            }
            if (screen != null)
            {
                screen.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(screen.gameObject);
            }
            notice = null;
            readyStatus = null;
            start = null;
            hud = null;
            endpoint = null;
        }

        private void RememberEndpoint()
        {
            if (endpoint == null)
                return;

            endpoint.Dispose();
            if (shown == DuelPage.Join)
            {
                joinAddress = endpoint.Address;
                joinPort = endpoint.Port;
            }
            else
                hostPort = endpoint.Port;
        }

        private void Focus(Selectable selectable) => events.SetSelectedGameObject(selectable.gameObject);

        private void Settings()
        {
            SideBackdrop();
            backdrop.color = new Color32(105, 117, 138, 255);
            style.Label(screen, new Rect(72, 49, 850, 68), "Settings & controls", 45).fontStyle = FontStyle.Bold;
            Focus(Option(150, () => DuelSettings.Fullscreen ? "Display    /    Fullscreen" : "Display    /    Windowed", DuelSettings.ToggleScreen));
            Option(206, () => $"Graphics    /    {DuelSettings.GraphicsName}", DuelSettings.CycleGraphics);
            Option(262, () => $"Volume    /    {DuelSettings.Volume}%", DuelSettings.CycleVolume);
            Option(318, () => $"Frame limit    /    {Application.targetFrameRate} FPS", DuelSettings.CycleCap);
            Option(374, () => $"Look speed    /    {DuelSettings.Sensitivity}%", DuelSettings.CycleLook);
            Option(430, () => DuelSettings.InvertY ? "Invert Y    /    On" : "Invert Y    /    Off", DuelSettings.ToggleInvert);
            Option(486, () => DuelSettings.Vibration ? "Vibration    /    On" : "Vibration    /    Off", DuelSettings.ToggleVibration);
            Option(542, () => DuelInput.AssistEnabled ? "Aim assist    /    On" : "Aim assist    /    Off", () => DuelInput.AssistEnabled=!DuelInput.AssistEnabled);
            style.Button(screen, new Rect(74, 601, 172, 51), "Back",
                () => navigate(session.State == SessionPhase.Lobby ? DuelPage.Pause : DuelPage.Home));
            ControlGuide();
        }

        private Button Option(float top, Func<string> caption, Action cycle)
        {
            var button = style.Button(screen, new Rect(74, top, 379, 50), caption(), cycle);
            var label = button.GetComponentInChildren<Text>();
            button.onClick.AddListener(() => label.text = caption());
            return button;
        }

        private void ControlGuide()
        {
            DuelUiStyle.Panel(screen, new Rect(495, 150, 710, 482), new Color32(10, 18, 31, 233));
            string[,] rows = {
                { "ACTION", "KEYBOARD", "PLAYSTATION", "XBOX" },
                { "Move / look", "WASD / mouse", "Left / right stick", "Left / right stick" },
                { "Run (hold)", "Left Shift", "L1 or L3", "LB or LS" },
                { "Jump x2", "Space", "Cross", "A" },
                { "Dodge", "Ctrl or E", "Circle", "B" },
                { "Light attack", "Left click", "Square", "X" },
                { "Heavy attack", "Right click", "Triangle", "Y" },
                { "Hero skill", "Q", "R1", "RB" },
                { "Menu", "Esc", "Options", "Menu" }
            };
            for (int row = 0; row < rows.GetLength(0); row++)
                for (int col = 0; col < 4; col++)
                    style.Label(screen, new Rect(522 + col * 171, 171 + row * 42, 166, 32),
                        rows[row, col], row == 0 ? 15 : 18).color = row == 0 ? DuelUiStyle.Gold : DuelUiStyle.Light;
            style.Label(screen, new Rect(522, 552, 650, 64),
                "After Light, press Jump, Heavy or Dodge within half a second.\nHold Run to jump or dodge normally. Tap Jump twice for a double jump.", 18).color = DuelUiStyle.Gold;
        }

        private static RectTransform CreateCanvas(Transform parent)
        {
            var gameObject = new GameObject("Duel interface", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            gameObject.transform.SetParent(parent);
            gameObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return gameObject.GetComponent<RectTransform>();
        }
    }
}
