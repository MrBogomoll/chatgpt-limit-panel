using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace QuotaOverlay {
  // Retained for the previous ChatGPT navigation rail. No observer is
  // created while that layout is unavailable in the desktop app.
  internal sealed class SidebarControlSnapshot {
    internal Rect RootBounds;
    internal readonly List<Rect> Controls=new List<Rect>();
    internal int Candidates;
    internal static double FooterStart(IList<RailRegion> controls) {
      var sorted=new List<RailRegion>(controls);sorted.Sort(delegate(RailRegion a,RailRegion b){return a.Top.CompareTo(b.Top);});
      double end=Double.NegativeInfinity,gap=0,footer=Double.NegativeInfinity;
      foreach(var c in sorted){if(!Double.IsNegativeInfinity(end)&&c.Top-end>gap){gap=c.Top-end;footer=c.Top;}end=Math.Max(end,c.Bottom);}
      return footer;
    }
    static bool AlignNavigation(IList<RailRegion> controls,IList<RailRegion> expected) {
      if(expected==null)return false;
      var actualTop=new List<RailRegion>();var expectedTop=new List<RailRegion>();
      double actualFooter=FooterStart(controls),expectedFooter=FooterStart(expected);
      foreach(var c in controls)if(c.Top<actualFooter)actualTop.Add(c);
      foreach(var c in expected)if(c.Top<expectedFooter)expectedTop.Add(c);
      Comparison<RailRegion> order=delegate(RailRegion a,RailRegion b){int n=a.Top.CompareTo(b.Top);return n!=0?n:a.Bottom.CompareTo(b.Bottom);};actualTop.Sort(order);expectedTop.Sort(order);
      if(actualTop.Count!=expectedTop.Count)return false;
      for(int i=0;i<actualTop.Count;i++)if(Math.Abs(actualTop[i].Top-expectedTop[i].Top)>2||Math.Abs(actualTop[i].Bottom-expectedTop[i].Bottom)>2)return false;
      for(int i=0;i<actualTop.Count;i++){actualTop[i].Top=expectedTop[i].Top;actualTop[i].Bottom=expectedTop[i].Bottom;}
      return true;
    }
    internal static IList<RailRegion> ResizeEnvelope(IList<RailRegion> controls,double heightChange) {
      var result=new List<RailRegion>();
      // shortcut: the rail gap separates ChatGPT navigation and footer; revalidate if their anchoring changes.
      double footer=FooterStart(controls);
      foreach(var c in controls)result.Add(new RailRegion{Top=c.Top+(c.Top>=footer?Math.Min(0,heightChange):0),Bottom=c.Bottom+(c.Top>=footer?Math.Max(0,heightChange):0)});
      return result;
    }
    internal static IList<RailRegion> ProjectFooter(IList<RailRegion> controls,double heightChange) {
      var result=new List<RailRegion>();double footer=FooterStart(controls);
      foreach(var c in controls){double shift=c.Top>=footer?heightChange:0;result.Add(new RailRegion{Top=c.Top+shift,Bottom=c.Bottom+shift});}
      return result;
    }
    internal IList<RailRegion> RelativeControls(double scale) {
      var result=new List<RailRegion>();
      foreach(var b in Controls)if(!b.IsEmpty&&b.Width>0&&b.Height>0&&b.Left<RootBounds.Left+49*scale&&b.Right>RootBounds.Left+3*scale&&b.Top<RootBounds.Bottom&&b.Bottom>RootBounds.Top)result.Add(new RailRegion{Top=b.Top-RootBounds.Top,Bottom=b.Bottom-RootBounds.Top});
      return result;
    }
    internal IList<RailRegion> Project(Native.Point before,Native.Point after,int width,int height,int afterWidth,int afterHeight,double scale,double afterScale,bool verifiedClientDocument,out bool verified,IList<RailRegion> expectedControls=null) {
      verified=false;
      if(width<=0||height<=0||afterWidth<=0||afterHeight<=0||scale<=0||Double.IsNaN(scale)||Double.IsInfinity(scale)||afterScale<=0||Double.IsNaN(afterScale)||Double.IsInfinity(afterScale)||Math.Abs(scale-afterScale)>.001||RootBounds.IsEmpty)return null;
      if(height!=afterHeight||(verifiedClientDocument&&Math.Abs(RootBounds.Height-height)>2)) {
        if(!verifiedClientDocument||RootBounds.Height<=0||Double.IsNaN(RootBounds.Height)||Double.IsInfinity(RootBounds.Height)||
          RootBounds.Width<Math.Min(width,afterWidth)-2||RootBounds.Width>Math.Max(width,afterWidth)+2||
          RootBounds.Left<Math.Min(before.X,after.X)-2||RootBounds.Left>Math.Max(before.X,after.X)+2||
          RootBounds.Top<Math.Min(before.Y,after.Y)-2||RootBounds.Top>Math.Max(before.Y,after.Y)+2)return null;
        var relative=new List<RailRegion>();
        foreach(var b in Controls)if(!b.IsEmpty&&b.Width>0&&b.Height>0&&b.Left<RootBounds.Left+49*scale&&b.Right>RootBounds.Left+3*scale&&b.Top<RootBounds.Bottom&&b.Bottom>RootBounds.Top)relative.Add(new RailRegion{Top=b.Top-RootBounds.Top,Bottom=b.Bottom-RootBounds.Top});
        if(!AlignNavigation(relative,expectedControls))return null;
        // The receipt can span two heights; reserve the swept bounds instead of discarding it.
        var envelope=ResizeEnvelope(relative,afterHeight-RootBounds.Height);
        double uncertainty=Math.Abs((double)after.Y-before.Y)+Math.Abs((double)afterHeight-height);
        double footer=FooterStart(relative);
        for(int i=0;i<envelope.Count;i++)if(relative[i].Top>=footer){envelope[i].Top-=uncertainty;envelope[i].Bottom+=uncertainty;}
        verified=true;return envelope;
      }
      if(width!=afterWidth||height!=afterHeight)return null;
      bool moved=before.X!=after.X||before.Y!=after.Y;
      bool fullClient=Math.Abs(RootBounds.Width-width)<=2&&Math.Abs(RootBounds.Height-height)<=2;
      if(verifiedClientDocument&&!fullClient)return null;
      verified=fullClient&&(moved?verifiedClientDocument:Math.Abs(RootBounds.Left-before.X)<=2&&Math.Abs(RootBounds.Top-before.Y)<=2);
      if(!moved&&fullClient&&!verified)return null;
      if(moved&&!verified)return null;
      // During translation, root and control bounds come from one cache receipt.
      // Never combine its screen coordinates with a later native window origin.
      double left=moved?RootBounds.Left:before.X,top=moved?RootBounds.Top:before.Y;
      var result=new List<RailRegion>();
      foreach(var b in Controls)if(!b.IsEmpty&&b.Width>0&&b.Height>0&&b.Left<left+49*scale&&b.Right>left+3*scale&&b.Top<top+height&&b.Bottom>top)result.Add(new RailRegion{Top=b.Top-top,Bottom=b.Bottom-top});
      // UIA batching is not an atomic frame guarantee. While moving, accept a
      // receipt only when it confirms the last verified relative control map.
      if(moved) {
        if(expectedControls==null||expectedControls.Count!=result.Count)return null;
        var expected=new List<RailRegion>(expectedControls);var actual=new List<RailRegion>(result);
        Comparison<RailRegion> order=delegate(RailRegion a,RailRegion b){int c=a.Top.CompareTo(b.Top);return c!=0?c:a.Bottom.CompareTo(b.Bottom);};expected.Sort(order);actual.Sort(order);
        for(int i=0;i<expected.Count;i++)if(Math.Abs(expected[i].Top-actual[i].Top)>2||Math.Abs(expected[i].Bottom-actual[i].Bottom)>2)return null;
        return new List<RailRegion>(expectedControls);
      }
      return result;
    }
  }
  internal sealed class SidebarGeometrySource:IDisposable {
    internal sealed class Sample {internal IntPtr Target;internal int Width,Height;internal double Scale;internal long At;internal bool Verified,FooterAnchored;internal IList<RailRegion> Controls;}
    readonly object gate=new object();readonly Stopwatch clock=Stopwatch.StartNew();Sample sample,anchorReference;
    bool busy,disposed;long next,lastRequested=-1000;
    internal Action Updated {get;set;}
    internal static IList<RailRegion> CurrentControls(Sample value,IntPtr target,int width,int height,double scale,long now) {
      if(value==null||value.Controls==null||value.Target!=target||width<=0||height<=0||scale<=0||Math.Abs(value.Scale-scale)>=.001||Double.IsNaN(scale)||Double.IsInfinity(scale)||now<value.At||now-value.At>3000)return null;
      if(value.Width==width&&value.Height==height)return value.Controls;
      return value.Verified?(value.FooterAnchored&&value.Width==width?SidebarControlSnapshot.ProjectFooter(value.Controls,height-value.Height):SidebarControlSnapshot.ResizeEnvelope(value.Controls,height-value.Height)):null;
    }
    internal static bool FooterTracksResize(Sample before,Sample after) {
      // Learn anchoring from two coherent document receipts, not from a guessed
      // footer location. Any navigation/offset change revokes the prediction.
      if(before==null||after==null||!before.Verified||!after.Verified||before.Target!=after.Target||Math.Abs(before.Scale-after.Scale)>.001||Math.Abs(before.Width-after.Width)>2||after.At<before.At||after.At-before.At>3000||before.Controls==null||after.Controls==null||before.Controls.Count!=after.Controls.Count)return false;
      var a=new List<RailRegion>(before.Controls);var b=new List<RailRegion>(after.Controls);
      Comparison<RailRegion> order=delegate(RailRegion x,RailRegion y){int n=x.Top.CompareTo(y.Top);return n!=0?n:x.Bottom.CompareTo(y.Bottom);};a.Sort(order);b.Sort(order);
      double oldFooter=SidebarControlSnapshot.FooterStart(a),newFooter=SidebarControlSnapshot.FooterStart(b),tolerance=2*after.Scale;bool navigation=false,footer=false;
      for(int i=0;i<a.Count;i++) {
        bool oldBottom=a[i].Top>=oldFooter,newBottom=b[i].Top>=newFooter;if(oldBottom!=newBottom)return false;
        if(oldBottom){footer=true;if(Math.Abs((a[i].Top-before.Height)-(b[i].Top-after.Height))>tolerance||Math.Abs((a[i].Bottom-before.Height)-(b[i].Bottom-after.Height))>tolerance)return false;}
        else {navigation=true;if(Math.Abs(a[i].Top-b[i].Top)>tolerance||Math.Abs(a[i].Bottom-b[i].Bottom)>tolerance)return false;}
      }
      return navigation&&footer&&(before.FooterAnchored||Math.Abs(before.Height-after.Height)>tolerance);
    }
    internal static IList<RailRegion> ProjectAnchoredReceipt(Sample receipt,int beforeWidth,int afterWidth,int afterHeight) {
      if(receipt==null||!receipt.FooterAnchored||beforeWidth!=afterWidth||Math.Abs(receipt.Width-afterWidth)>2)return null;
      return SidebarControlSnapshot.ProjectFooter(receipt.Controls,afterHeight-receipt.Height);
    }
    AutomationElement document;IntPtr documentTarget;bool documentFillsClient;
    long lastDuration;int lastControls,lastVisited;bool lastBottom;string lastError;
    internal object Debug {get{lock(gate)return new{busy=busy,duration=lastDuration,controls=lastControls,candidates=lastVisited,bottom=lastBottom,anchored=sample!=null&&sample.FooterAnchored,error=lastError,age=sample==null?-1:clock.ElapsedMilliseconds-sample.At};}}
    internal static SidebarControlSnapshot MeasureSnapshot(AutomationElement root,uint excludedProcess) {
      var filters=new List<System.Windows.Automation.Condition>();
      foreach(var type in new[]{ControlType.Window,ControlType.Document,ControlType.Button,ControlType.Hyperlink,ControlType.MenuItem,ControlType.TabItem,ControlType.ComboBox,ControlType.CheckBox,ControlType.Edit})filters.Add(new PropertyCondition(AutomationElement.ControlTypeProperty,type));
      var request=new CacheRequest{TreeScope=TreeScope.Subtree,TreeFilter=new OrCondition(filters.ToArray()),AutomationElementMode=AutomationElementMode.None};
      foreach(var property in new[]{AutomationElement.BoundingRectangleProperty,AutomationElement.ProcessIdProperty,AutomationElement.ControlTypeProperty})request.Add(property);
      var cachedRoot=root.GetUpdatedCache(request);var result=new SidebarControlSnapshot{RootBounds=cachedRoot.Cached.BoundingRectangle};
      var pending=new Stack<AutomationElement>();pending.Push(cachedRoot);
      while(pending.Count>0) {
        if(++result.Candidates>4096)return null;var element=pending.Pop();var c=element.Cached;
        if(c.ProcessId==excludedProcess)continue;
        if(c.ControlType!=ControlType.Document&&c.ControlType!=ControlType.Window)result.Controls.Add(c.BoundingRectangle);
        var children=element.CachedChildren;for(int i=children.Count-1;i>=0;i--)pending.Push(children[i]);
      }
      return result;
    }
    internal static IList<RailRegion> MeasureControls(AutomationElement root,double left,double top,double height,double scale,uint excludedProcess,out int visited) {
      var snapshot=MeasureSnapshot(root,excludedProcess);visited=snapshot==null?4097:snapshot.Candidates;if(snapshot==null)return null;
      var result=new List<RailRegion>();foreach(var b in snapshot.Controls)if(!b.IsEmpty&&b.Width>0&&b.Height>0&&b.Left<left+49*scale&&b.Right>left+3*scale&&b.Top<top+height&&b.Bottom>top)result.Add(new RailRegion{Top=b.Top-top,Bottom=b.Bottom-top});return result;
    }
    internal IList<RailRegion> Read(IntPtr target,int width,int height,double scale){
      lock(gate){long now=clock.ElapsedMilliseconds;if(disposed||target==IntPtr.Zero)return null;
        bool changed=sample==null||sample.Target!=target||sample.Width!=width||sample.Height!=height||Math.Abs(sample.Scale-scale)>=.001;
        if(!busy&&(now>=next||(changed&&now-lastRequested>=100))){busy=true;lastRequested=now;next=now+1000;ThreadPool.QueueUserWorkItem(delegate{
          Sample value=null;long began=clock.ElapsedMilliseconds,measuredAt=began;int count=0,visited=0;bool bottom=false;string error=null;
          try{Native.Rect current;var origin=new Native.Point();
            if(Native.IsWindow(target)&&Native.GetClientRect(target,out current)&&current.Right==width&&current.Bottom==height&&Native.ClientToScreen(target,ref origin)){
              var controls=new List<RailRegion>();
              // Query the app web document only. Our own monitor window must
              // stay outside the accessibility query.
              if(document==null||documentTarget!=target){document=AutomationElement.FromHandle(target).FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document));documentTarget=target;documentFillsClient=false;}
              var root=document;if(root==null)throw new InvalidOperationException("Document unavailable");measuredAt=clock.ElapsedMilliseconds;
              var snapshot=MeasureSnapshot(root,(uint)Process.GetCurrentProcess().Id);if(snapshot==null)throw new InvalidOperationException("Incomplete rail measurement");visited=snapshot.Candidates;
              var afterOrigin=new Native.Point();Native.Rect afterRect;bool verified;
              if(Native.GetClientRect(target,out afterRect)&&Native.ClientToScreen(target,ref afterOrigin)) {
                Sample previous;lock(gate)previous=sample;
                var expected=previous!=null&&previous.Target==target&&Math.Abs(previous.Scale-scale)<.001?previous.Controls:null;
                var measured=snapshot.Project(origin,afterOrigin,width,height,afterRect.Right,afterRect.Bottom,scale,Native.GetDpiForWindow(target)/96.0,documentFillsClient,out verified,expected);documentFillsClient=documentFillsClient||verified;
                if(measured!=null) {
                  bool anchored=false;
                  if(verified) {
                    var receipt=new Sample{Target=target,Width=(int)Math.Round(snapshot.RootBounds.Width),Height=(int)Math.Round(snapshot.RootBounds.Height),Scale=scale,At=measuredAt,Verified=true,Controls=snapshot.RelativeControls(scale)};
                    lock(gate){receipt.FooterAnchored=FooterTracksResize(anchorReference,receipt);if(!disposed)anchorReference=receipt;}
                    var projected=ProjectAnchoredReceipt(receipt,width,afterRect.Right,afterRect.Bottom);
                    if(projected!=null){measured=projected;anchored=true;}
                  }
                  controls.AddRange(measured);bool bottomKnown=false;foreach(var control in controls)if(control.Bottom>afterRect.Bottom-120*scale&&control.Top>afterRect.Bottom/2)bottomKnown=true;count=controls.Count;bottom=bottomKnown;
                  if(controls.Count>=3&&bottomKnown)value=new Sample{Target=target,Width=afterRect.Right,Height=afterRect.Bottom,Scale=scale,At=measuredAt,Verified=verified,FooterAnchored=anchored,Controls=controls};
                }
              }
            }
          }catch(Exception exception){document=null;documentFillsClient=false;error=exception.GetType().Name;}
          Action updated=null;
          lock(gate){busy=false;lastDuration=clock.ElapsedMilliseconds-measuredAt;lastControls=count;lastVisited=visited;lastBottom=bottom;lastError=error;if(!disposed&&lastDuration<=1600&&value!=null){sample=value;updated=Updated;}}
          if(updated!=null)updated();
        });}
        return CurrentControls(sample,target,width,height,scale,now);
      }
    }
    public void Dispose(){lock(gate){disposed=true;sample=null;anchorReference=null;}}
  }
}
