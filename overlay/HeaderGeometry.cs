using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace QuotaOverlay {
  // Physical coordinates relative to the ChatGPT client. A move, or a resize
  // from the top, only changes the client origin and needs no new UIA query.
  internal sealed class HeaderSlot {
    internal readonly double Start, End, Center;
    internal HeaderSlot(double start,double end,double center) {
      Start=start;End=end;Center=center;
    }

    internal double? PositionForLeft(double left,int width,double panelWidth) {
      double travel=Math.Min(width,End)-Start-panelWidth;
      if(travel<=0||Double.IsNaN(left)||Double.IsInfinity(left))return null;
      return Math.Max(0,Math.Min(1,(left-Start)/travel));
    }

    internal Placement Place(double x,double y,int width,int height,double scale,string mode,double full,double compact,double ultra,double? position=null) {
      double available=Math.Min(width,End)-Start;
      if(mode=="full"&&full*scale>available)mode="compact";
      if(mode=="compact"&&compact*scale>available)mode="ultra";
      double w=(mode=="full"?full:mode=="compact"?compact:ultra)*scale,h=30*scale,top=Center-h/2;
      if(!(scale>0&&Start>=0&&top>=0&&top+h<=height&&w>0&&w<=available))
        return new Placement();
      double offset=(available-w)*Math.Max(0,Math.Min(1,position??0));
      return new Placement {Visible=true,Compact=mode!="full",Mode=mode,
        X=x+Start+offset,Y=y+top,Width=w,Height=h};
    }

    internal static Placement Floating(double x,double y,int width,int height,double scale,string mode,
        double full,double compact,double ultra,double? fx,double? fy) {
      double margin=4*scale;
      if(height<38*scale)return new Placement();
      var area=new HeaderSlot(margin,width-margin,margin+15*scale);
      var p=area.Place(x,y,width,height,scale,mode,full,compact,ultra);
      if(p.Visible) {
        p.X+=(width-2*margin-p.Width)*Math.Max(0,Math.Min(1,fx??.5));
        p.Y+=(height-2*margin-p.Height)*Math.Max(0,Math.Min(1,fy??0));
      }
      return p;
    }

    internal static HeaderSlot Menu(Rect bar,double width,double scale,double captionStart) {
      if(bar.IsEmpty||bar.Width<=0||bar.Height<=0||bar.Top<0||bar.Bottom>48*scale)return null;
      // Some borderless Electron windows don't expose caption buttons to UIA
      // or DWM. Always leave at least three 46 DIP system button slots free.
      double right=width-138*scale;
      if(captionStart>0)right=Math.Min(right,captionStart);
      return new HeaderSlot(bar.Right+8*scale,right-8*scale,bar.Top+bar.Height/2);
    }

    internal static HeaderSlot Chat(Rect header,List<Rect> buttons,List<Rect> controls,double scale) {
      if(header.IsEmpty||header.Height<30*scale||header.Top<0||header.Bottom>112*scale)return null;
      double middle=header.Top+header.Height/2;
      Rect title=Rect.Empty;
      // The leading compose icon in a collapsed sidebar isn't the chat title.
      // Use a button in the left cluster only, never an editor tab or message.
      foreach(Rect b in buttons) {
        if(b.IsEmpty||b.Left<header.Left-1||b.Left>header.Left+82*scale||
          b.Width<=36*scale||b.Height<16*scale||b.Top>middle||b.Bottom<middle)continue;
        if(title.IsEmpty||b.Left<title.Left)title=b;
      }
      if(title.IsEmpty)return null;
      double right=header.Right;
      foreach(Rect b in controls) {
        // A toolbar can span the whole title and all actions. Its children,
        // not the enclosing rectangle, define the available space.
        if(b.IsEmpty||b.Contains(title)||b.Width<=1||b.Height<=1||b.Bottom<=middle-15*scale||
          b.Top>=middle+15*scale||b.Right<=title.Right+1)continue;
        right=Math.Min(right,b.Left);
      }
      // An absent action cluster can mean a partially constructed UI tree.
      if(right>=header.Right)return null;
      return new HeaderSlot(title.Right+12*scale,right-8*scale,middle);
    }
  }

  internal sealed class HeaderGeometrySource:IDisposable {
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")]
    static extern int GetCaptionButtons(IntPtr handle,int attribute,out Native.Rect buttons,int bytes);
    readonly object gate=new object();
    readonly Stopwatch clock=Stopwatch.StartNew();
    internal Action Updated;
    internal sealed class Sample {
      internal IntPtr Target;
      internal int Width;
      internal double Scale;
      internal long At;
      internal string Row;
      internal HeaderSlot Slot;

      long followUntil;
      internal HeaderSlot Resolve(IntPtr target,int width,double scale,string row,long now,bool moving=false) {
        if(Target!=target||Slot==null||Row!=row||Scale!=scale||now<At)return null;
        if(now-At>2000&&now>followUntil)return null;
        // UIA can trail a native resize for the entire drag. Only extend a
        // still-valid sample, with a short grace for the final measurement.
        if(moving)followUntil=now+400;
        if(width==Width)return Slot;
        // Caption buttons follow the window. A split editor can cap the chat
        // independently, so don't claim extra chat space until it is measured.
        double delta=row=="menu"?width-Width:Math.Min(0,width-Width);
        return new HeaderSlot(Slot.Start,Slot.End+delta,Slot.Center);
      }
    }
    Sample sample;
    bool busy,disposed;
    long next,lastRequested=-1000;
    string lastError;
    internal object Describe(HeaderSlot slot,string row) {
      lock(gate)return new {row=row,start=slot==null?0:slot.Start,end=slot==null?0:slot.End,error=lastError};
    }

    internal HeaderSlot Read(IntPtr target,int width,double scale,string row,bool following) {
      lock(gate) {
        if(disposed||target==IntPtr.Zero||width<=0||scale<=0)return null;
        long now=clock.ElapsedMilliseconds;
        bool changed=sample==null||target!=sample.Target||width!=sample.Width||scale!=sample.Scale||row!=sample.Row;
        if(!busy&&(now>=next||(changed&&now-lastRequested>=80))) {
          busy=true;lastRequested=now;next=now+(row=="chat"?400:1000);
          ThreadPool.QueueUserWorkItem(delegate {
            HeaderSlot slot=null;string error=null;bool moving=false;
            try {slot=Measure(target,width,scale,row,out moving);}
            catch(Exception e){error=e.GetType().Name;ClearElements();}
            Action update=null;
            lock(gate) {
              busy=false;
              if(disposed)return;
              lastError=error;
              // Never replace valid relative coordinates with a measurement
              // taken across two different positions of a moving window.
              if(moving||error!=null||(following&&slot==null))next=clock.ElapsedMilliseconds+(error==null?80:400);
              else if(clock.ElapsedMilliseconds-now<1600) {
                sample=new Sample{Target=target,Width=width,Scale=scale,Row=row,At=now,Slot=slot};
                update=Updated;
              }
            }
            if(update!=null)update();
          });
        }
        return sample==null?null:sample.Resolve(target,width,scale,row,now,following);
      }
    }

    static Rect Relative(Rect rect,Rect document) {
      if(!rect.IsEmpty)rect.Offset(-document.X,-document.Y);
      return rect;
    }

    // Only the single background reader touches these references. Recheck
    // bounds on every sample, but avoid walking the application tree each time.
    IntPtr elementTarget;
    AutomationElement doc,menu,header;
    long rediscoverAt;
    void ClearElements() {doc=null;menu=null;header=null;}
    internal HeaderSlot Measure(IntPtr target,int width,double scale,string row,out bool moving) {
      moving=false;
      var before=new Native.Point();
      if(!Native.ClientToScreen(target,ref before))return null;
      if(elementTarget!=target||clock.ElapsedMilliseconds>=rediscoverAt) {
        ClearElements();elementTarget=target;rediscoverAt=clock.ElapsedMilliseconds+15000;
      }
      if(doc==null)doc=AutomationElement.FromHandle(target).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document));
      if(doc==null)return null;
      var bounds=doc.Current.BoundingRectangle;
      if(bounds.IsEmpty){ClearElements();return null;}
      if(Math.Abs(bounds.Width-width)>2){moving=true;return null;}
      if(menu==null)menu=doc.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.MenuBar));
      if(menu==null||menu.Current.IsOffscreen){ClearElements();return null;}
      HeaderSlot slot;
      if(row=="menu") {
        Native.Rect caption,window;double start=0;
        if(GetCaptionButtons(target,5,out caption,16)==0&&caption.Right>caption.Left&&Native.GetWindowRect(target,out window))
          start=caption.Left+window.Left-before.X;
        slot=HeaderSlot.Menu(Relative(menu.Current.BoundingRectangle,bounds),width,scale,start);
      } else {
        slot=MeasureChat(bounds,scale);
        if(slot==null)header=null;
      }
      Native.Rect client;var after=new Native.Point();
      if(!Native.GetClientRect(target,out client)||!Native.ClientToScreen(target,ref after))return null;
      if(client.Right!=width||Native.GetDpiForWindow(target)/96.0!=scale||
         Math.Abs(bounds.X-before.X)>2||Math.Abs(bounds.Y-before.Y)>2||
         Math.Abs(bounds.X-after.X)>2||Math.Abs(bounds.Y-after.Y)>2){moving=true;return null;}
      return slot;
    }

    AutomationElement FindHeader(Rect bounds,double scale) {
      // Inspect only the shell and its header. Never cache the conversation
      // subtree, accessible names, chat titles, text values or input contents.
      var shell=TreeWalker.RawViewWalker.GetParent(menu);
      if(shell==null)return null;
      var groups=shell.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Group));
      foreach(AutomationElement group in groups) {
        var rect=Relative(group.Current.BoundingRectangle,bounds);
        if(rect.IsEmpty||rect.Height<30*scale||rect.Height>64*scale||rect.Top<20*scale||rect.Bottom>112*scale)continue;
        if(group.Current.ClassName.StartsWith("shell-header-controls",StringComparison.Ordinal))return group;
      }
      return null;
    }

    HeaderSlot MeasureChat(Rect bounds,double scale) {
      if(header==null)header=FindHeader(bounds,scale);
      if(header==null)return null;
      var request=new CacheRequest{TreeScope=TreeScope.Subtree,TreeFilter=Automation.RawViewCondition,AutomationElementMode=AutomationElementMode.None};
      foreach(var prop in new[]{AutomationElement.BoundingRectangleProperty,AutomationElement.ControlTypeProperty,AutomationElement.IsOffscreenProperty})request.Add(prop);
      var snapshot=header.GetUpdatedCache(request);
      var area=Relative(snapshot.Cached.BoundingRectangle,bounds);
      if(snapshot.Cached.IsOffscreen||area.IsEmpty||area.Top<20*scale||area.Height>64*scale)return null;
      var buttons=new List<Rect>();var controls=new List<Rect>();
      var pending=new Stack<AutomationElement>();pending.Push(snapshot);
      while(pending.Count>0) {
        var element=pending.Pop();var c=element.Cached;
        if(!c.IsOffscreen&&c.ControlType!=ControlType.Group&&c.ControlType!=ControlType.ToolBar) {
          var rect=Relative(c.BoundingRectangle,bounds);
          controls.Add(rect);
          if(c.ControlType==ControlType.Button)buttons.Add(rect);
        }
        var children=element.CachedChildren;
        for(int i=0;i<children.Count;i++)pending.Push(children[i]);
      }
      return HeaderSlot.Chat(area,buttons,controls,scale);
    }
    public void Dispose(){lock(gate){disposed=true;sample=null;Updated=null;}}
  }
}
