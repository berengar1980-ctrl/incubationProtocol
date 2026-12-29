using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
namespace SurvivalWorld
{
    public static class ControlInput
    {
        public static Vector2 Move
        {
            get {
#if ENABLE_INPUT_SYSTEM
                var k=Keyboard.current; if(k==null) return Vector2.zero;
                return Vector2.ClampMagnitude(new Vector2((k.dKey.isPressed?1:0)-(k.aKey.isPressed?1:0),(k.wKey.isPressed?1:0)-(k.sKey.isPressed?1:0)),1);
#else
                return Vector2.ClampMagnitude(new Vector2((Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0),(Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0)),1);
#endif
            }
        }
        public static float Rotate {
            get {
#if ENABLE_INPUT_SYSTEM
                var k=Keyboard.current; return k==null?0:(k.eKey.isPressed?1:0)-(k.qKey.isPressed?1:0);
#else
                return (Input.GetKey(KeyCode.E)?1:0)-(Input.GetKey(KeyCode.Q)?1:0);
#endif
            }
        }
        public static float Zoom {
            get {
#if ENABLE_INPUT_SYSTEM
                if(Mouse.current==null)return 0;
                float delta=Mouse.current.scroll.ReadValue().y;
                // Uniform mode already reports one unit per notch. Legacy Windows mode reports 120.
                if(InputSystem.settings.scrollDeltaBehavior==InputSettings.ScrollDeltaBehavior.KeepPlatformSpecificInputRange &&
                    (Application.platform==RuntimePlatform.WindowsEditor||Application.platform==RuntimePlatform.WindowsPlayer))
                    delta/=120f;
                return delta;
#else
                return Input.mouseScrollDelta.y;
#endif
            }
        }
        public static Vector2 MousePosition {
            get {
#if ENABLE_INPUT_SYSTEM
                return Mouse.current==null?new Vector2(Screen.width/2f,Screen.height/2f):Mouse.current.position.ReadValue();
#else
                return Input.mousePosition;
#endif
            }
        }
        public static bool Interact {
            get {
#if ENABLE_INPUT_SYSTEM
                return Keyboard.current!=null && Keyboard.current.fKey.wasPressedThisFrame;
#else
                return Input.GetKeyDown(KeyCode.F);
#endif
            }
        }
        public static bool Sprint {
            get {
#if ENABLE_INPUT_SYSTEM
                return Keyboard.current!=null && Keyboard.current.leftShiftKey.isPressed;
#else
                return Input.GetKey(KeyCode.LeftShift);
#endif
            }
        }
        public static bool PointerOverHud
        {
            get {
                var p=MousePosition;return (p.x<290&&Screen.height-p.y<562)||p.y<70;
            }
        }
        public static bool Fire {
            get {
#if ENABLE_INPUT_SYSTEM
                return Mouse.current!=null&&Mouse.current.leftButton.isPressed;
#else
                return Input.GetMouseButton(0);
#endif
            }
        }
        public static bool Aim {
            get {
#if ENABLE_INPUT_SYSTEM
                return Mouse.current!=null&&Mouse.current.rightButton.isPressed;
#else
                return Input.GetMouseButton(1);
#endif
            }
        }
        public static bool Reload {
            get {
#if ENABLE_INPUT_SYSTEM
                return Keyboard.current!=null&&Keyboard.current.rKey.wasPressedThisFrame;
#else
                return Input.GetKeyDown(KeyCode.R);
#endif
            }
        }
        public static bool ZoomModifier {
            get {
#if ENABLE_INPUT_SYSTEM
                return Keyboard.current!=null&&Keyboard.current.leftCtrlKey.isPressed;
#else
                return Input.GetKey(KeyCode.LeftControl);
#endif
            }
        }
        public static bool Crouch {
            get {
#if ENABLE_INPUT_SYSTEM
                return Keyboard.current!=null&&(Keyboard.current.leftCtrlKey.wasPressedThisFrame||Keyboard.current.rightCtrlKey.wasPressedThisFrame);
#else
                return (Input.GetKeyDown(KeyCode.LeftControl)||Input.GetKeyDown(KeyCode.RightControl));
#endif
            }
        }
        public static bool Jump {
            get {
#if ENABLE_INPUT_SYSTEM
                return Keyboard.current!=null&&Keyboard.current.spaceKey.wasPressedThisFrame;
#else
                return Input.GetKeyDown(KeyCode.Space);
#endif
            }
        }
        public static bool Gesture {
            get {
#if ENABLE_INPUT_SYSTEM
                return Keyboard.current!=null&&Keyboard.current.gKey.wasPressedThisFrame;
#else
                return Input.GetKeyDown(KeyCode.G);
#endif
            }
        }
        public static bool TestHit {
            get {
#if ENABLE_INPUT_SYSTEM
                return Keyboard.current!=null&&Keyboard.current.hKey.wasPressedThisFrame;
#else
                return Input.GetKeyDown(KeyCode.H);
#endif
            }
        }
        public static bool TestDeath {
            get {
#if ENABLE_INPUT_SYSTEM
                return Keyboard.current!=null&&Keyboard.current.kKey.wasPressedThisFrame;
#else
                return Input.GetKeyDown(KeyCode.K);
#endif
            }
        }
        public static int WeaponKey {
            get {
#if ENABLE_INPUT_SYSTEM
                var k=Keyboard.current;if(k==null)return -1;
                var keys=new[]{k.digit1Key,k.digit2Key,k.digit3Key,k.digit4Key};
                for(int i=0;i<keys.Length;i++)if(keys[i].wasPressedThisFrame)return i;
#else
                var keys=new[]{KeyCode.Alpha1,KeyCode.Alpha2,KeyCode.Alpha3,KeyCode.Alpha4};
                for(int i=0;i<keys.Length;i++)if(Input.GetKeyDown(keys[i]))return i;
#endif
                return -1;
            }
        }
    }
}
