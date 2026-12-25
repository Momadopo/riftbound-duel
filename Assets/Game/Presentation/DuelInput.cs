using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Riftbound
{
    internal sealed class DuelInput : IDisposable
    {
        private readonly InputActionMap gameplay = new InputActionMap("Duel");
        private readonly InputActionMap menu = new InputActionMap("Menu Shortcuts");
        private readonly InputAction move;
        private readonly InputAction mouse;
        private readonly InputAction stickLook;
        private readonly InputAction strike;
        private readonly InputAction heavy;
        private readonly InputAction jump;
        private readonly InputAction sprint;
        private readonly InputAction skill;
        private readonly InputAction dodge;
        private readonly InputAction options;
        private readonly InputAction back;
        private readonly InputAction previous;
        private readonly InputAction next;
        private Gamepad gamepad;
        private float noticeUntil;
        private float rumbleUntil;

        public DuelInput()
        {
            InputSystem.settings.defaultDeadzoneMin = 0.15f;
            move = gameplay.AddAction("Move", InputActionType.Value);
            move.AddBinding("<Gamepad>/leftStick");
            move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            mouse = gameplay.AddAction("Mouse look", binding: "<Mouse>/delta");
            stickLook = gameplay.AddAction("Controller look", binding: "<Gamepad>/rightStick");
            strike = Button(gameplay, "Basic attack", "<Mouse>/leftButton", "<Gamepad>/buttonWest");
            skill = Button(gameplay, "Primary ability", "<Keyboard>/q", "<Gamepad>/rightShoulder");
            dodge = Button(gameplay, "Dodge", "<Keyboard>/leftCtrl", "<Gamepad>/buttonEast");
            dodge.AddBinding("<Keyboard>/e");
            jump = Button(gameplay, "Jump", "<Keyboard>/space", "<Gamepad>/buttonSouth");
            sprint = Button(gameplay, "Run", "<Keyboard>/leftShift", "<Gamepad>/leftShoulder");
            sprint.AddBinding("<Gamepad>/leftStickPress");
            sprint.AddBinding("<Keyboard>/rightShift");
            sprint.wantsInitialStateCheck = true;
            heavy = Button(gameplay, "Heavy", "<Mouse>/rightButton", "<Gamepad>/buttonNorth");
            options = Button(menu, "Options", "<Keyboard>/escape", "<Gamepad>/start");
            back = menu.AddAction("Back", InputActionType.Button, "<Gamepad>/buttonEast");
            previous = menu.AddAction("Previous hero", InputActionType.Button, "<Gamepad>/leftShoulder");
            next = menu.AddAction("Next hero", InputActionType.Button, "<Gamepad>/rightShoulder");
            gamepad = Gamepad.current;
            menu.Enable();
        }

        public static bool AssistEnabled
        {
            get => PlayerPrefs.GetInt("soft-lock",1)!=0;
            set => PlayerPrefs.SetInt("soft-lock",value?1:0);
        }

        public CombatAction? ElementPressed()
        {
            var k=Keyboard.current;
            var p=Gamepad.current;
            if (k!=null)
            {
                if (k.fKey.wasPressedThisFrame) return CombatAction.ElementAttack;
                if (k.rKey.wasPressedThisFrame) return CombatAction.Defense;
                if (k.tKey.wasPressedThisFrame) return CombatAction.Special;
                if (k.zKey.wasPressedThisFrame) return CombatAction.Mobility;
                if (k.xKey.wasPressedThisFrame) return CombatAction.Utility;
                if (k.cKey.wasPressedThisFrame) return CombatAction.Extra;
                if (k.vKey.wasPressedThisFrame) return CombatAction.Ultimate;
            }
            if (p==null) return null;
            if (p.leftTrigger.isPressed)
            {
                if (p.buttonWest.wasPressedThisFrame) return CombatAction.Special;
                if (p.buttonSouth.wasPressedThisFrame) return CombatAction.Mobility;
                if (p.buttonNorth.wasPressedThisFrame) return CombatAction.Utility;
                if (p.buttonEast.wasPressedThisFrame) return CombatAction.Extra;
                if (p.rightShoulder.wasPressedThisFrame) return CombatAction.Ultimate;
            }
            if(p.rightTrigger.wasPressedThisFrame) return CombatAction.ElementAttack;
            if(p.dpad.down.wasPressedThisFrame) return CombatAction.Defense;
            return null;
        }

        public bool UsesPad { get; private set; }
        public bool Sprinting => sprint.IsPressed();
        public bool JumpPressed => jump.WasPressedThisFrame();
        public bool OptionsPressed => options.WasPressedThisFrame();
        public bool OptionsOnPad => OptionsPressed && options.activeControl?.device is Gamepad;
        public bool EscapePressed => Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        public bool BackPressed => back.WasPressedThisFrame();
        public bool PreviousPressed => previous.WasPressedThisFrame();
        public bool NextPressed => next.WasPressedThisFrame();
        public Vector2 Move => move.ReadValue<Vector2>();

        public Vector2 Look
        {
            get
            {
                Vector2 stick = stickLook.ReadValue<Vector2>();
                Vector2 delta = mouse.ReadValue<Vector2>() * 0.09f +
                    stick * (stick.magnitude * 175f * Mathf.Min(Time.unscaledDeltaTime, 0.05f));
                if (DuelSettings.InvertY) delta.y = -delta.y;
                return delta * DuelSettings.LookScale;
            }
        }

        public CombatAction? ActionPressed => dodge.WasPressedThisFrame() ? CombatAction.Dodge :
            heavy.WasPressedThisFrame() ? CombatAction.Heavy :
            strike.WasPressedThisFrame() ? CombatAction.Strike :
            skill.WasPressedThisFrame() ? CombatAction.Skill : (CombatAction?)null;

        public string ControllerNotice { get; private set; } = string.Empty;

        public void RefreshController()
        {
            var current = Gamepad.current;
            if (current == null || Keyboard.current?.anyKey.wasPressedThisFrame == true ||
                Mouse.current?.leftButton.wasPressedThisFrame == true)
                UsesPad = false;
            else if (current.leftTrigger.isPressed || current.rightTrigger.isPressed || current.leftStick.IsActuated(0.22f) || current.rightStick.IsActuated(0.22f) ||
                current.buttonSouth.isPressed || current.buttonWest.isPressed || current.buttonNorth.isPressed ||
                current.startButton.isPressed || current.dpad.IsActuated())
                UsesPad = true;
            if (gamepad != current)
            {
                ControllerNotice = current == null ? "Controller disconnected. Keyboard and mouse available." : "Controller connected.";
                noticeUntil = Time.unscaledTime + 3;
                gamepad = current;
            }
            if (Time.unscaledTime >= noticeUntil) ControllerNotice = string.Empty;
        }

        /// <summary>Short controller vibration (low = heavy motor, high = light motor). Only while playing on a pad.</summary>
        public void Rumble(float low, float high, float seconds)
        {
            var pad = Gamepad.current;
            if (pad == null || !UsesPad || !gameplay.enabled || !DuelSettings.Vibration)
                return;
            pad.SetMotorSpeeds(Mathf.Clamp01(low), Mathf.Clamp01(high));
            rumbleUntil = Time.unscaledTime + seconds;
        }

        private void StopRumble()
        {
            if (rumbleUntil <= 0f)
                return;
            rumbleUntil = 0f;
            Gamepad.current?.ResetHaptics();
        }

        public void SetGameplay(bool active)
        {
            if (rumbleUntil > 0f && (!active || Time.unscaledTime >= rumbleUntil))
                StopRumble();
            if (active == gameplay.enabled)
                return;

            if (active)
                gameplay.Enable();
            else
                gameplay.Disable();
        }

        public void Dispose()
        {
            StopRumble();
            gameplay.Dispose();
            menu.Dispose();
        }

        private static InputAction Button(InputActionMap map, string name, string keyboard, string pad)
        {
            var action = map.AddAction(name, InputActionType.Button, keyboard);
            action.AddBinding(pad);
            return action;
        }
    }
}
