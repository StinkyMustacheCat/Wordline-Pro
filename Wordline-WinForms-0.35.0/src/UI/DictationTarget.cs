using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Wordline {
 public static class DictationTarget {
  [StructLayout(LayoutKind.Sequential)]struct KeyInput {public ushort key,scan;public uint flags,time;public UIntPtr extra;}
  [StructLayout(LayoutKind.Sequential)]struct MouseInput {public int x,y;public uint data,flags,time;public UIntPtr extra;}
  [StructLayout(LayoutKind.Explicit)]struct InputUnion {[FieldOffset(0)]public KeyInput keyboard;[FieldOffset(0)]public MouseInput mouse;}
  [StructLayout(LayoutKind.Sequential)]struct Input {public uint type;public InputUnion data;}
  [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
  [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,Input[] values,int size);
  const uint Unicode=0x0004,KeyUp=0x0002;
  public static bool TryType(string text){
   if(String.IsNullOrWhiteSpace(text))return false;
   try{
    IntPtr window=GetForegroundWindow();uint process;GetWindowThreadProcessId(window,out process);
    if(window==IntPtr.Zero||process==(uint)Process.GetCurrentProcess().Id)return false;
    var focus=AutomationElement.FocusedElement;if(focus==null||!focus.Current.IsEnabled||!focus.Current.IsKeyboardFocusable||focus.Current.IsPassword)return false;
    var control=focus.Current.ControlType;
    if(control!=ControlType.Edit&&control!=ControlType.Document)return false;
    object pattern;
    if(focus.TryGetCurrentPattern(ValuePattern.Pattern,out pattern)&&((ValuePattern)pattern).Current.IsReadOnly)return false;
    if(control==ControlType.Document&&!focus.TryGetCurrentPattern(TextPattern.Pattern,out pattern))return false;
    if(window!=GetForegroundWindow())return false;
    string value=text.Trim()+" ";var inputs=new Input[value.Length*2];int at=0;
    foreach(char c in value){inputs[at++]=new Input{type=1,data=new InputUnion{keyboard=new KeyInput{scan=c,flags=Unicode}}};inputs[at++]=new Input{type=1,data=new InputUnion{keyboard=new KeyInput{scan=c,flags=Unicode|KeyUp}}};}
    return SendInput((uint)inputs.Length,inputs,Marshal.SizeOf(typeof(Input)))==(uint)inputs.Length;
   }catch{return false;}
  }
 }
}
