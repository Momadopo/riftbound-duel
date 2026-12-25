using System;
using System.Globalization;
using System.Net.NetworkInformation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Riftbound
{
    internal sealed class EndpointMenu : IDisposable
    {
        private readonly LanDuelSession session;
        private readonly bool joining;
        private readonly string[] interfaces;
        private readonly Text status;
        private readonly Text targetLabel;
        private readonly Text addressLabel;
        private readonly Text portLabel;
        private Keyboard keyboard;
        private bool editPort;
        private string error = string.Empty;
        private int adapter;

        public EndpointMenu(Transform parent, DuelUiStyle style, LanDuelSession session,
            (DuelPage Page, Action Back, string Address, string Port) form)
        {
            this.session = session;
            joining = form.Page == DuelPage.Join;
            Address = form.Address;
            Port = form.Port;
            interfaces = joining ? Array.Empty<string>() : ReadAdapters();
            style.Label(parent, new Rect(69, 64, 447, 64), joining ? "Join a duel" : "Host a duel", 48).fontStyle = FontStyle.Bold;
            style.Label(parent, new Rect(72, 139, 266, 28), joining ? "HOST IPv4 ADDRESS" : "LISTEN ADAPTER", 15).color = DuelUiStyle.Muted;
            style.Label(parent, new Rect(340, 139, 130, 28), "UDP PORT", 15).color = DuelUiStyle.Muted;
            var addressButton = style.Button(parent, new Rect(72, 174, 248, 48), string.Empty, SelectAddress);
            addressLabel = addressButton.GetComponentInChildren<Text>();
            var portButton = style.Button(parent, new Rect(340, 174, 130, 48), string.Empty, () => editPort = true);
            portLabel = portButton.GetComponentInChildren<Text>();
            editPort = !joining;
            targetLabel = style.Label(parent, new Rect(72, 233, 270, 28), string.Empty, 15);
            FirstFocus = addressButton;
            AddKeypad(parent, style);
            status = style.Label(parent, new Rect(72, 520, 438, 60), string.Empty, 16);
            style.Button(parent, new Rect(72, 598, 250, 54), joining ? "Connect" : "Open room", Connect);
            style.Button(parent, new Rect(340, 598, 130, 54), "Back", form.Back);
            Refresh();
        }

        public Selectable FirstFocus { get; }
        public string Address { get; private set; }
        public string Port { get; private set; }

        public void Refresh()
        {
            BindKeyboard(Keyboard.current);
            if (keyboard != null && keyboard.backspaceKey.wasPressedThisFrame)
                EnterKey('<');
            addressLabel.text = AddressLabel();
            portLabel.text = string.IsNullOrEmpty(Port) ? "Enter port" : Port;
            targetLabel.text = editPort ? "Editing port" : "Editing IPv4 address";
            status.text = string.IsNullOrEmpty(error) ? session.Notice : error;
        }

        public void Dispose() => BindKeyboard(null);

        private void AddKeypad(Transform parent, DuelUiStyle style)
        {
            style.Button(parent, new Rect(348, 230, 122, 36), "Clear", Clear);
            const string keys = "123456789.0<";
            for (int i = 0; i < keys.Length; i++)
            {
                char key = keys[i];
                if (key == '.' && !joining)
                    continue;
                var rect = new Rect(72 + i % 3 * 138, 289 + i / 3 * 52, 122, 44);
                style.Button(parent, rect, key == '<' ? "Del" : key.ToString(), () => EnterKey(key));
            }
        }

        private static string[] ReadAdapters()
        {
            try
            {
                var addresses = LanAddress.Available();
                if (addresses.Length == 0)
                    return new[] { "127.0.0.1" };
                Array.Resize(ref addresses, addresses.Length + 1);
                addresses[addresses.Length - 1] = "127.0.0.1";
                return addresses;
            }
            catch (NetworkInformationException)
            {
                return new[] { "127.0.0.1" };
            }
        }

        private void SelectAddress()
        {
            if (joining)
                editPort = false;
            else
                adapter = (adapter + 1) % interfaces.Length;
        }

        private string AddressLabel()
        {
            if (joining)
                return string.IsNullOrEmpty(Address) ? "Enter IPv4 address" : Address;

            string selected = interfaces[adapter];
            return selected == "127.0.0.1" ? "127.0.0.1  (local only)" : selected + "  ›";
        }

        private void Clear()
        {
            if (editPort)
                Port = string.Empty;
            else
                Address = string.Empty;
            error = string.Empty;
        }

        private void EnterKey(char key)
        {
            if (editPort && key == '.')
                return;

            error = string.Empty;
            if (editPort)
                Port = Edit(Port, key, 5);
            else
                Address = Edit(Address, key, 15);
        }

        private static string Edit(string previous, char key, int capacity)
        {
            if (key == '<')
                return previous.Length > 0 ? previous.Substring(0, previous.Length - 1) : previous;

            return previous.Length < capacity ? previous + key : previous;
        }

        private void BindKeyboard(Keyboard current)
        {
            if (current == keyboard)
                return;
            if (keyboard != null)
                keyboard.onTextInput -= TypeCharacter;
            keyboard = current;
            if (keyboard != null)
                keyboard.onTextInput += TypeCharacter;
        }

        private void TypeCharacter(char character)
        {
            if ((character >= '0' && character <= '9') || character == '.')
                EnterKey(character);
        }

        private void Connect()
        {
            if (!ushort.TryParse(Port, NumberStyles.None, CultureInfo.InvariantCulture, out ushort parsed) || parsed == 0)
            {
                error = "Enter a port from 1 to 65535.";
                return;
            }

            error = string.Empty;
            if (joining)
                session.Join(Address, parsed);
            else
                session.Host(interfaces[adapter], parsed);
        }
    }
}
