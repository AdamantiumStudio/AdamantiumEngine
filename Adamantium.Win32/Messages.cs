using System;
using System.Runtime.InteropServices;
using Adamantium.Mathematics;

namespace Adamantium.Win32
{
   public static class Messages
   {
      [DllImport("user32.dll")]
      [return: MarshalAs(UnmanagedType.Bool)]
      public static extern bool PeekMessage(out Message lpMsg, IntPtr hWnd, WindowMessages wMsgFilterMin,
         WindowMessages wMsgFilterMax, PeekMessageFlag wRemoveMsg);

      [DllImport("user32.dll")]
      public static extern int GetMessage(out Message lpMsg, IntPtr hWnd, WindowMessages wMsgFilterMin,
         WindowMessages wMsgFilterMax);

      [DllImport("user32.dll")]
      public static extern bool TranslateMessage([In] ref Message lpMsg);

      [DllImport("user32.dll")]
      public static extern IntPtr DispatchMessage([In] ref Message lpmsg);

      [DllImport("user32.dll")]
      public static extern IntPtr SendMessage(IntPtr hWnd, UInt32 msg, IntPtr wParam, IntPtr lParam);

      [DllImport("user32.dll")]
      [return: MarshalAs(UnmanagedType.Bool)]
      public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

      [DllImport("user32.dll")]
      public static extern uint RegisterWindowMessage(string message);

      /// <summary>Any message in the thread's queue (QS_ALLINPUT), touch and pen input among them (Windows 8 and later).
      /// </summary>
      public const uint AllInput = 0x1CFF;

      /// <summary>A WM_TIMER due in the thread's queue (QS_TIMER).</summary>
      public const uint TimerInput = 0x0010;

      /// <summary>Wakes for input already in the queue too, not only new input (MWMO_INPUTAVAILABLE).</summary>
      public const uint InputAvailable = 0x0004;

      /// <summary>Waits up to <paramref name="milliseconds"/> for a message to the calling thread, or for one of
      /// <paramref name="handles"/>; <c>uint.MaxValue</c> waits without end.</summary>
      [DllImport("user32.dll", SetLastError = true)]
      public static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr handles, uint milliseconds, uint wakeMask,
         uint flags);

      /// <summary>Sends <paramref name="window"/> a WM_TIMER every <paramref name="milliseconds"/>, by
      /// <paramref name="id"/>; delivered from the thread's message loops, a modal one of the system's too.</summary>
      [DllImport("user32.dll", SetLastError = true)]
      public static extern UIntPtr SetTimer(IntPtr window, UIntPtr id, uint milliseconds, IntPtr callback);

      /// <summary>Stops the timer <paramref name="id"/> of <paramref name="window"/>.</summary>
      [DllImport("user32.dll", SetLastError = true)]
      [return: MarshalAs(UnmanagedType.Bool)]
      public static extern bool KillTimer(IntPtr window, UIntPtr id);

      /// <summary>Lets <paramref name="message"/> from processes of a lower integrity level reach
      /// <paramref name="window"/>, or stops it: an elevated process hears the shell only so.</summary>
      [DllImport("user32.dll", SetLastError = true)]
      [return: MarshalAs(UnmanagedType.Bool)]
      public static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, MessageFilterAction action,
         ref CHANGEFILTERSTRUCT status);

      public static Vector2<double> PointFromLParam(IntPtr lParam)
      {
         var coordinates = (Environment.Is64BitProcess ? lParam.ToInt64() : lParam.ToInt32());
         int x = unchecked((short)coordinates);
         int y = unchecked((short)(coordinates >> 16));
         return new Vector2<double>(x, y);
      }

      public static IntPtr LParamFromPoint(Vector2<double> p)
      {
         int value = ((ushort)p.Y << 16 | (ushort)p.X);
         return new IntPtr(value);
      }

      public static Int32 GetWheelDelta(IntPtr wParam)
      {
         var wheelDelta = Environment.Is64BitProcess ? wParam.ToInt64() : wParam.ToInt32();
         var delta = unchecked((short)(wheelDelta >> 16));
         return delta;
      }

      /// <summary>GET_POINTERID_WPARAM: the id of the pointer a WM_POINTER message is about.</summary>
      public static uint GetPointerId(IntPtr wParam) => (uint)(wParam.ToInt64() & 0xFFFF);

      public static MouseModifiers GetXButton(WindowMessages msg, IntPtr wParam)
      {
         switch (msg)
         {
            case WindowMessages.Xbuttondblclk:
            case WindowMessages.Xbuttondown:
            case WindowMessages.Xbuttonup:
               return GetMouseButtons(wParam, WordPart.HiWord);
            default:
               throw new ArgumentException("There is no corresponding Window message was paased");
         }
      }

      public static MouseModifiers GetMouseModifyKeys(WindowMessages msg, IntPtr wParam)
      {
         switch (msg)
         {
            case WindowMessages.Mousemove:
            case WindowMessages.LeftButtondblclk:
            case WindowMessages.RightButtondblclk:
            case WindowMessages.MiddleButtondblclk:
            case WindowMessages.LeftButtondown:
            case WindowMessages.RightButtondown:
            case WindowMessages.MiddleButtondown:
            case WindowMessages.LeftButtonup:
            case WindowMessages.RightButtonup:
            case WindowMessages.MiddleButtonup:
               return GetMouseButtons(wParam, WordPart.WholeWord);
            case WindowMessages.MouseWheel:
            case WindowMessages.MouseHwheel:
               return GetMouseButtons(wParam, WordPart.HiWord);
            case WindowMessages.Xbuttondblclk:
            case WindowMessages.Xbuttondown:
            case WindowMessages.Xbuttonup:
               return GetMouseButtons(wParam, WordPart.LoWord);
            default:
               throw new ArgumentException("There is no corresponding Window message was paased");
         }
      }

      private static MouseModifiers GetMouseButtons(IntPtr wParam, WordPart wordPart)
      {
         var modifiers = Environment.Is64BitProcess ? wParam.ToInt64() : wParam.ToInt32();
         MouseModifiers keys;
         switch (wordPart)
         {
            case WordPart.LoWord:
               keys = (MouseModifiers)(unchecked((short)modifiers));
               break;
            case WordPart.HiWord:
               keys = (MouseModifiers)(unchecked((short)modifiers) >> 16);
               break;
            default:
               keys = (MouseModifiers)modifiers;
               break;
         }
         return keys;
      }


      /// <summary>
      /// Returns keyboard key from wParam
      /// </summary>
      /// <param name="wParam"></param>
      /// <returns></returns>
      public static uint GetKey(IntPtr wParam)
      {
         return (uint)(Environment.Is64BitProcess ? wParam.ToInt64() : wParam.ToInt32());
      }

      public static KeyParameters GetKeyParameters(IntPtr lParam)
      {
         var state = Environment.Is64BitProcess ? lParam.ToInt64() : lParam.ToInt32();
         KeyParameters parameters = new KeyParameters();
         parameters.RepeatCount = (unchecked((short)state));
         parameters.ScanCode = (byte)(state >> 16);
         parameters.IsExtendedKey = Convert.ToBoolean((byte)(state >> 24) & 1);
         parameters.ContextCode = ((byte)(state >> 29) & 1);
         var previousState = (int)(state & 0x40000000);
         parameters.PreviousState = previousState == 0
            ? parameters.PreviousState = KeyStates.Up
            : parameters.PreviousState = KeyStates.Down;

         return parameters;
      }

      public static WindowActivation GetWindowActivationState(IntPtr wParam)
      {
         var state = Environment.Is64BitProcess ? wParam.ToInt64() : wParam.ToInt32();
         return (WindowActivation)(unchecked((short)state));
      }

      public static Char GetChar(IntPtr wParam)
      {
         var @char = Environment.Is64BitProcess ? wParam.ToInt64() : wParam.ToInt32();
         return (Char)@char;
      }
   }
}
