using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using QuotaOverlay;

// This entry point deliberately replaces Program.Main at compile time. Most cases
// never show a window; the viewport case uses only its own offscreen no-activate
// window. No tray is installed; previews are written under the runner's temp dir.
class OverlayNativeTest {
  static void ProDisplayTest(OverlayWindow window,string directory) {
    var shortRow=Row("5 ч","∞","—","—","","normal");shortRow["unlimited"]=true;
    var weekly=Row("Нед.","33%","16.11","23:36","","normal");
    var message=new Dictionary<string,object>{{"rows",new object[]{shortRow,weekly}},{"credits",new Dictionary<string,object>{{"display","300k"},{"balance","300000"},{"tone","normal"},{"stale",false}}}};
    Invoke(window,"Apply",message);
    foreach(string visibility in new[]{"auto","both","weekly"}) {
      Invoke(window,"SetQuotaVisibility",visibility);
      foreach(string mode in new[]{"full","compact","ultra"}) {
        Invoke(window,"SetMode",mode);
        Check(Field<StackPanel[]>(window,"quotaRows")[0].Visibility==(visibility=="both"?Visibility.Visible:Visibility.Collapsed),"short block visibility follows preference");
        Check(Field<TextBlock[]>(window,"values")[0].Text=="∞","no-limit value is infinity");
        Check(Field<Border[]>(window,"progressTracks")[0].Visibility==Visibility.Collapsed,"infinity has no fake percentage bar");
        Check(Field<Border>(window,"panel").Height<169,"Pro panel shrinks with real content");
        var panel=Field<Border>(window,"panel");var surface=Field<Grid>(window,"surface");surface.Measure(new Size(46,panel.Height));surface.Arrange(new Rect(0,0,46,panel.Height));surface.UpdateLayout();
        var track=Field<Border[]>(window,"progressTracks")[1];
        Rect trackBounds=track.TransformToAncestor(panel).TransformBounds(new Rect(new Point(),track.RenderSize));
        Check(trackBounds.Bottom<=panel.Height-panel.Padding.Bottom-panel.BorderThickness.Bottom+0.01,"weekly bar must fit above the shared bottom inset in "+mode+"/"+visibility);
        Check(ColorOf(Field<System.Windows.Shapes.Path>(window,"progressOutline").Stroke)==ColorOf(Field<Border[]>(window,"progressFills")[1].Background),"contour uses weekly when short is unlimited");
        if(mode=="ultra"&&visibility=="both") {
          Check(Field<TextBlock[]>(window,"values")[0].Visibility==Visibility.Visible,"ultra both mode shows infinity");
          Check(Field<Border>(window,"divider").Visibility==Visibility.Visible,"ultra infinity has the agreed thin divider above the weekly bar");
        }
        string preview=Environment.GetEnvironmentVariable("QUOTA_PRO_PREVIEWS");
        if(!String.IsNullOrEmpty(preview)){Directory.CreateDirectory(preview);Invoke(window,"SavePreview");File.Copy(Path.Combine(directory,"panel.png"),Path.Combine(preview,visibility+"-"+mode+".png"),true);}
      }
    }
    Invoke(window,"SetTaskbarEnabled",true);Invoke(window,"SetTaskbarContent","credits");
    var taskbar=Field<TaskbarWindow>(window,"taskbarWindow");
    var upper=(TextBlock)typeof(TaskbarWindow).GetField("upper",PrivateInstance).GetValue(taskbar);
    var lower=(TextBlock)typeof(TaskbarWindow).GetField("lower",PrivateInstance).GetValue(taskbar);
    Check(upper.Text=="300k"&&lower.Visibility==Visibility.Collapsed,"taskbar credits use one compact value");
    Check(Grid.GetRowSpan(upper)==2,"single taskbar value occupies both rows");
    Invoke(window,"SetTaskbarContent","percentages");
    Check(upper.Text=="33%"&&lower.Visibility==Visibility.Collapsed,"weekly taskbar shows one percentage");
    Invoke(window,"SetQuotaVisibility","both");Check(upper.Text=="∞"&&lower.Text=="33%"&&lower.Visibility==Visibility.Visible,"both taskbar retains infinity");
    shortRow["marker"]="устар.";weekly["marker"]="устар.";message["stale"]=true;Invoke(window,"Apply",message);Invoke(window,"SetMode","ultra");
    Check(Field<TextBlock[]>(window,"values")[0].Opacity<1&&Field<TextBlock>(window,"staleLabel").Visibility==Visibility.Collapsed,"stale ultra infinity dims without adding a label or growing");
    Invoke(window,"SetTaskbarEnabled",false);
    Apply(window,Row("5 ч","—","—","—","","unknown"),weekly);Invoke(window,"SetQuotaVisibility","auto");
    Check(Field<StackPanel[]>(window,"quotaRows")[0].Visibility==Visibility.Visible,"unknown short quota must not hide");
    var saved=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(directory,"settings.json"))) as Dictionary<string,object>;
    Check(Convert.ToString(saved["quotaVisibility"])=="auto"&&Convert.ToString(saved["taskbarContent"])=="percentages","new settings persist");
    Console.WriteLine("PASS native pro-display");
  }
  static readonly BindingFlags PrivateInstance=BindingFlags.NonPublic|BindingFlags.Instance;
  static OverlayWindow NewWindow(string statePath) {
    var window=new OverlayWindow(statePath,new ThemeResolver(Path.Combine(Path.GetDirectoryName(statePath),"test-app-config.toml"),delegate{return false;}),null,delegate{return null;});
    // Screens in these tests belong to isolated STATIC fixtures, not to the app.
    window.readHeader=delegate(IntPtr target,int width,double scale,string row) {
      return row=="menu"?new HeaderSlot(374*scale,width-146*scale,18*scale):new HeaderSlot(197*scale,width-126*scale,59*scale);
    };
    // Keep native fixtures independent of real application events and timers.
    Invoke(window,"StopTracking");return window;
  }
  static void Check(bool condition,string message) { if(!condition)throw new Exception(message); }
  static T Field<T>(OverlayWindow window,string name) {
    var field=typeof(OverlayWindow).GetField(name,PrivateInstance);
    Check(field!=null,"native overlay must provide the "+name+" state for its presentation");
    return (T)field.GetValue(window);
  }
  static MethodInfo Method(string name) {
    var method=typeof(OverlayWindow).GetMethod(name,PrivateInstance);
    Check(method!=null,"native overlay must implement "+name+" for compact mode");return method;
  }
  static void Invoke(OverlayWindow window,string name,params object[] arguments) {
    try { Method(name).Invoke(window,arguments); }
    catch(TargetInvocationException error) { throw error.InnerException??error; }
  }
  static Dictionary<string,object> Row(string period,string value,string date,string time,string marker,string tone) {
    double numeric;object remaining=Double.TryParse(value.TrimEnd('%'),NumberStyles.Float,CultureInfo.InvariantCulture,out numeric)?(object)numeric:null;
    return new Dictionary<string,object> { {"period",period},{"value",value},{"date",date},{"time",time},{"marker",marker},{"tone",tone},{"remaining",remaining} };
  }
  static void Apply(OverlayWindow window,Dictionary<string,object> first,Dictionary<string,object> second) {
    Invoke(window,"Apply",new Dictionary<string,object> { {"rows",new object[] { first,second }} });
  }
  static void Known(OverlayWindow window) {
    Apply(window,Row("5 ч","100%","31.12","23:59","устар.","normal"),Row("Нед.","100%","31.12","00:00","устар.","normal"));
  }
  static void AssertUnshown(OverlayWindow window,bool allowOwnHandle=false) {
    Check(!window.IsVisible,"native tests must never show the overlay");
    Check(allowOwnHandle || Field<IntPtr>(window,"hwnd")==IntPtr.Zero,"native layout tests must never create the overlay HWND");
  }
  static Color ColorOf(Brush brush) { return ((SolidColorBrush)brush).Color; }
  static Color ParseColor(string value) { return (Color)ColorConverter.ConvertFromString(value); }
  static double Channel(byte component) {
    double value=component/255.0;return value<=0.04045?value/12.92:Math.Pow((value+0.055)/1.055,2.4);
  }
  static double Luminance(Color value) { return 0.2126*Channel(value.R)+0.7152*Channel(value.G)+0.0722*Channel(value.B); }
  static void AssertReadableColor(OverlayWindow window,int index,string expected) {
    Color background=ColorOf(Field<Border>(window,"panel").Background);
    foreach(string name in new[] { "values","times" }) {
      Color foreground=ColorOf(Field<TextBlock[]>(window,name)[index].Foreground);
      Check(foreground==ParseColor(expected),name+"["+index+"] must apply the model's muted tone "+expected);
      double contrast=(Math.Max(Luminance(background),Luminance(foreground))+0.05)/(Math.Min(Luminance(background),Luminance(foreground))+0.05);
      Check(contrast>=4.5,name+"["+index+"] contrast must be readable; actual "+contrast.ToString("F2",CultureInfo.InvariantCulture));
    }
  }
  static void TrayMenuTest(OverlayWindow window) {
    using(var stream=typeof(OverlayWindow).Assembly.GetManifestResourceStream("ChatGPTLimitPanel.TrayIcon"))
    using(var icon=new System.Drawing.Icon(stream,32,32)) {
      Check(icon.Width==32&&icon.Height==32,"branded icon must load at native tray DPI sizes");
      using(var bitmap=icon.ToBitmap()) {
        bitmap.Save(Path.Combine(Path.GetDirectoryName(Field<string>(window,"stateFile")),"tray-icon.png"),System.Drawing.Imaging.ImageFormat.Png);
        Check(bitmap.GetPixel(0,0).A==0,"tray icon corners must remain transparent");
        var colors=new HashSet<int>();int smooth=0;
        for(int y=0;y<bitmap.Height;y++)for(int x=0;x<bitmap.Width;x++) {
          var color=bitmap.GetPixel(x,y);colors.Add(color.ToArgb());if(color.A>0&&color.A<255)smooth++;
        }
        Check(colors.Count>32&&smooth>0,"tray must preserve full-color antialiasing instead of indexed black-backed artwork");
      }
    }
    Invoke(window,"SetupTrayMenu");var menu=Field<ContextMenu>(window,"trayMenu");
    var panelMenu=Field<ContextMenu>(window,"optionsMenu");
    Check(Object.ReferenceEquals(menu.Template,panelMenu.Template)&&Object.ReferenceEquals(menu.Resources,panelMenu.Resources),"tray must share panel styles and theme resources");
    int separators=0;bool resetAction=false;
    foreach(object item in menu.Items) {
      var separator=item as Separator;if(separator!=null){separators++;Check(separator.Style!=null,"tray separators must explicitly use the themed style");}
      var action=item as MenuItem;if(action!=null&&Convert.ToString(action.Tag)=="availableResets")resetAction=true;
    }
    Check(separators==2&&resetAction,"tray must expose reset details alongside its themed separators");
    Check(((MenuItem)menu.Items[menu.Items.Count-1]).Tag.ToString()=="stop"&&Convert.ToString(((MenuItem)Field<MenuItem>(window,"taskbarTrayItem").Parent).Tag)=="taskbar","stop remains direct while placement contains taskbar controls");
    Check(menu.Items.Count==8&&Convert.ToString(((MenuItem)Field<MenuItem>(window,"trayShowResetsItem").Parent).Tag)=="panelContent"&&Object.ReferenceEquals(Field<MenuItem>(window,"trayShowResetsItem").Parent,Field<MenuItem>(window,"trayShowCreditsItem").Parent),"tray groups supplementary content without duplicating toggles");
    Check(panelMenu.Items.Count==13&&panelMenu.Items[0]==Field<MenuItem>(window,"detailsItem")&&Convert.ToString(((MenuItem)Field<MenuItem>(window,"showResetsItem").Parent).Tag)=="panelContent"&&Convert.ToString(((MenuItem)Field<MenuItem>(window,"fullProgressItem").Parent).Parent is MenuItem?((MenuItem)((MenuItem)Field<MenuItem>(window,"fullProgressItem").Parent).Parent).Tag:null)=="appearance","main menu groups content and appearance while preserving direct actions");
    Invoke(window,"SelectTheme","light");
    Check(ColorOf(menu.Background)==ParseColor(ThemePalette.Light.MenuSurface),"tray must follow light theme");
    Invoke(window,"SelectLanguage","en");
    Check(Convert.ToString(((MenuItem)menu.Items[0]).Header)=="Refresh now","tray must follow language");
    var pause=Field<MenuItem>(window,"pause");pause.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    Check(Convert.ToString(pause.Header)==PanelLanguage.Text("en","resume"),"pause must update live");
    var toggle=Field<MenuItem>(window,"taskbarTrayItem");toggle.IsChecked=true;toggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    Check(Field<bool>(window,"taskbarEnabled"),"tray toggle must still enable percentages");
    toggle.IsChecked=false;toggle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    foreach(string theme in new[]{"dark","light"}) {
      Invoke(window,"SelectTheme",theme);Invoke(window,"SelectLanguage","ru");
      menu.Measure(new Size(400,600));menu.Arrange(new Rect(new Point(),menu.DesiredSize));menu.UpdateLayout();
      var image=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth*2),(int)Math.Ceiling(menu.ActualHeight*2),192,192,PixelFormats.Pbgra32);image.Render(menu);
      var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
      using(var file=File.Create(Path.Combine(Path.GetDirectoryName(Field<string>(window,"stateFile")),"tray-"+theme+".png")))encoder.Save(file);
    }
    Console.WriteLine("PASS native tray-menu: branded icon and shared themed menu actions");
  }
  static void LiveTrayTest(ref OverlayWindow window,string directory) {
    Check(!Field<bool>(window,"liveTrayIcon"),"live tray must be opt in");
    Invoke(window,"SetupTrayMenu");MenuClick(Field<MenuItem>(window,"fullBothItem"));
    Apply(window,Row("5 ч","50%","31.12","23:59","","normal"),Row("Нед.","75%","31.12","00:00","","normal"));
    using(var stream=typeof(OverlayWindow).Assembly.GetManifestResourceStream("ChatGPTLimitPanel.TrayIcon"))
      typeof(OverlayWindow).GetField("trayIcon",PrivateInstance).SetValue(window,new System.Drawing.Icon(stream,32,32));
    MenuClick(Field<MenuItem>(window,"liveTrayItem"));
    Check(Field<bool>(window,"liveTrayIcon")&&Field<MenuItem>(window,"liveTrayPanelItem").IsChecked,"both menus must reflect saved live choice");
    var first=Field<System.Drawing.Icon>(window,"dynamicTrayIcon");Invoke(window,"UpdateProgress");
    Check(Object.ReferenceEquals(first,Field<System.Drawing.Icon>(window,"dynamicTrayIcon")),"unchanged data must not allocate or update tray every tick");
    using(var icon=(System.Drawing.Icon)Method("CreateLiveTrayIcon").Invoke(window,new object[]{46}))using(var bitmap=icon.ToBitmap()) {
      Check(bitmap.GetPixel(0,0).A==0,"dynamic icon must retain transparent corners");
      var shortFill=bitmap.GetPixel(12,17);var shortEmpty=bitmap.GetPixel(34,17);var weekFill=bitmap.GetPixel(28,29);
      Check(shortFill.G>shortFill.R&&shortEmpty.G==shortEmpty.R+5&&weekFill.B>weekFill.R,"bars must show actual independent percentages and shared palette");
      bitmap.Save(Path.Combine(directory,"tray-live.png"),System.Drawing.Imaging.ImageFormat.Png);
    }
    string shortOutline=Field<string>(window,"trayIconState");MenuClick(Field<MenuItem>(window,"weeklyProgressItem"));
    Check(Field<string>(window,"trayIconState")!=shortOutline,"shared contour source must update the tray immediately");
    Apply(window,Row("5 ч","0%","31.12","23:59","","critical"),Row("Нед.","75%","31.12","00:00","","normal"));
    using(var icon=(System.Drawing.Icon)Method("CreateLiveTrayIcon").Invoke(window,new object[]{46}))using(var bitmap=icon.ToBitmap()) {
      var end=bitmap.GetPixel(34,17);Check(end.R>end.B,"known zero must be a full red bar");
    }
    Apply(window,Row("5 ч","—","—","—","","unknown"),Row("Нед.","75%","31.12","00:00","устар.","normal"));
    string stale=Field<string>(window,"trayIconState");
    using(var icon=(System.Drawing.Icon)Method("CreateLiveTrayIcon").Invoke(window,new object[]{46}))using(var bitmap=icon.ToBitmap()) {
      var empty=bitmap.GetPixel(12,17);Check(empty.R==65&&empty.G==70&&empty.B==75,"unknown must leave an empty neutral bar");
    }
    Invoke(window,"SelectTheme","light");Check(Field<string>(window,"trayIconState")!=stale,"theme changes must refresh live graphics");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<bool>(window,"liveTrayIcon"),"live choice must survive restart");
    Invoke(window,"SetLiveTrayIcon",false);window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(!Field<bool>(window,"liveTrayIcon"),"static choice must survive restart");
    Known(window);Console.WriteLine("PASS native live-tray: real bars, source, zero, unknown, stale, cache and persisted opt in");
  }
  static void FloatingPanelTest(ref OverlayWindow window,string directory) {
    foreach(double scale in new[]{1.0,1.25,1.5,2.0})foreach(string mode in new[]{"full","compact","ultra"}) {
      foreach(double fraction in new[]{-1.0,0.0,.5,1.0,2.0}) {
        var place=Layout.PlaceFloating(-1920,100,1200*scale,850*scale,scale,mode,fraction,fraction);
        Check(place.Visible&&place.Mode==mode,"floating mode must retain the chosen size when it fits");
        Check(place.X>=-1920+4*scale-.01&&place.Y>=100+4*scale-.01&&place.X+place.Width<=-1920+1196*scale+.01&&place.Y+place.Height<=100+846*scale+.01,"floating rectangle must stay within the client area at every DPI and monitor origin");
      }
    }
    var defaultFree=Layout.PlaceFloating(0,0,1200,1000,1,"compact",null,null);
    Check(defaultFree.X==4&&defaultFree.Y==1000-Layout.BottomClearance-Layout.CompactHeight,"floating defaults must be beside the rail with the existing footer clearance, never screen centre");
    Check(Layout.PlaceFloating(0,0,500,150,1,"full",null,null).Mode=="compact","short clients must use compact when full does not fit");
    Check(Layout.PlaceFloating(0,0,500,70,1,"full",null,null).Mode=="ultra","tiny clients must use ultra when compact does not fit");
    Check(!Layout.PlaceFloating(0,0,40,70,1,"ultra",null,null).Visible,"do not display outside an undersized client");
    Check(Field<bool>(window,"sidebarPinned"),"existing installations must remain pinned by default");
    Known(window);Invoke(window,"SetupTrayMenu");
    var freeItems=Field<List<MenuItem>>(window,"placementChoices").Where(m=>(string)m.Tag=="placement_free").ToArray();
    MenuClick(freeItems.Last());
    Check(!Field<bool>(window,"sidebarPinned")&&freeItems.Length==2&&freeItems.All(i=>i.IsChecked),"tray must allow free placement even if the header is unavailable");
    // A synthetic frame keeps this preference/drag test isolated from external windows.
    var type=typeof(OverlayWindow).GetNestedType("TargetFrame",BindingFlags.NonPublic);var frame=Activator.CreateInstance(type,true);
    Action<string,object> put=delegate(string key,object value){type.GetField(key,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(frame,value);};
    put("Show",true);put("Scale",1.5);put("Origin",new Native.Point{X=-1200,Y=120});put("Rect",new Native.Rect{Right=1500,Bottom=1200});
    put("Placement",new Placement{X=-900,Y=800,Width=69,Height=Layout.HeightForMode("compact",false,false,Field<int>(window,"staleRowCount"))*1.5,Mode="compact",Visible=true});
    typeof(OverlayWindow).GetField("lastSidebarFrame",PrivateInstance).SetValue(window,frame);
    Invoke(window,"MoveSidebarTo",-500.0,900.0);
    var moved=Layout.PlaceFloating(-1200,120,1500,1200,1.5,"compact",Field<double?>(window,"floatingX"),Field<double?>(window,"floatingY"),false,false,Field<int>(window,"staleRowCount"));
    Check(Math.Abs(moved.X+500)<.01&&Math.Abs(moved.Y-900)<.01,"two-axis drag must retain the pointer offset in physical pixels");
    // Persist through the same pin toggle, without touching the rail coordinate.
    Invoke(window,"SelectHeaderPlacement","menu");Invoke(window,"SelectHeaderPlacement","free");
    double? x=Field<double?>(window,"floatingX"),y=Field<double?>(window,"floatingY");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(!Field<bool>(window,"sidebarPinned")&&Field<double?>(window,"floatingX")==x&&Field<double?>(window,"floatingY")==y,"floating setting and coordinates must survive restart");
    MenuClick(Field<List<MenuItem>>(window,"resetPositionItems").First());
    Check(Field<double?>(window,"floatingX")==null&&Field<double?>(window,"floatingY")==null,"reset must clear active floating coordinates");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<bool>(window,"sidebarPinned")&&Field<string>(window,"orientation")=="horizontal"&&Field<string>(window,"headerPlacement")=="menu","reset from free placement must persist on the top bar");Known(window);
    Console.WriteLine("PASS native floating-panel: pin toggle, two-axis drag, client/DPI bounds, fallback and persisted independent coordinates");
  }
  static void LayoutTest(OverlayWindow window) {
    Invoke(window,"SetCompact",false);
    Known(window);
    var panel=Field<Border>(window,"panel");
    panel.Measure(new Size(Layout.PanelWidth,panel.Height));
    panel.Arrange(new Rect(0,0,Layout.PanelWidth,panel.Height));panel.UpdateLayout();
    double available=panel.ActualWidth-panel.Padding.Left-panel.Padding.Right-panel.BorderThickness.Left-panel.BorderThickness.Right;
    Check(available>0,"panel must leave positive content width");
    foreach(string name in new[] { "periods","values","dates","times","markers" }) {
      var labels=Field<TextBlock[]>(window,name);
      for(int i=0;i<labels.Length;i++) {
        var label=labels[i];if(label.Visibility!=Visibility.Visible)continue;
        Check(label.Text.Length>0,name+"["+i+"] must be populated");
        Check(label.ActualWidth>0 && label.ActualWidth<=available+0.01,name+" must use the available panel width");
        var text=new FormattedText(label.Text,CultureInfo.GetCultureInfo("ru-RU"),label.FlowDirection,
          new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch),label.FontSize,label.Foreground);
        Check(text.WidthIncludingTrailingWhitespace<=label.ActualWidth+0.01,
          name+"["+i+"] '"+label.Text+"' needs "+text.WidthIncludingTrailingWhitespace.ToString("F2",CultureInfo.InvariantCulture)+
          " DIP but has "+label.ActualWidth.ToString("F2",CultureInfo.InvariantCulture)+" DIP");
        Rect bounds=label.TransformToAncestor(panel).TransformBounds(new Rect(new Point(0,0),label.RenderSize));
        Check(bounds.Bottom<=panel.ActualHeight-panel.Padding.Bottom-panel.BorderThickness.Bottom+0.01,name+" must fit vertically");
      }
    }
    var times=Field<TextBlock[]>(window,"times");
    Check(times[0].FontWeight==FontWeights.Bold && times[1].FontWeight==FontWeights.Bold,"reset times must stay bold in both rows");
    AssertFullPresentation(window);
    Console.WriteLine("PASS native layout: 100%, dates, Cyrillic labels, stale markers and bold times fit "+available.ToString("F2",CultureInfo.InvariantCulture)+" DIP");
  }
  static void ToneTest(OverlayWindow window) {
    Invoke(window,"SetCompact",false);
    Apply(window,Row("5 ч","10%","23.10","19:55","","critical"),Row("Нед.","30%","29.10","21:10","","warning"));
    AssertReadableColor(window,0,"#E6A0A1");AssertReadableColor(window,1,"#E3B382");
    var dates=Field<TextBlock[]>(window,"dates");var periods=Field<TextBlock[]>(window,"periods");
    Check(dates[0].Text=="23.10" && dates[1].Text=="29.10","both reset dates must be populated");
    Check(periods[0].Text=="5 ч" && periods[1].Text=="Нед.","both period labels must be populated");
    Check(Field<TextBlock[]>(window,"times")[0].Text=="19:55" && Field<TextBlock[]>(window,"times")[1].Text=="21:10","both reset times must be populated");
    Apply(window,Row("5 ч","31%","23.10","19:55","","normal"),Row("Нед.","100%","29.10","21:10","","normal"));
    AssertReadableColor(window,0,"#ECECEE");AssertReadableColor(window,1,"#ECECEE");
    Console.WriteLine("PASS native tones: muted critical/warning/normal colours reach both values and times with contrast >= 4.5");
  }
  static void UnknownTest(OverlayWindow window) {
    Invoke(window,"SetCompact",false);
    foreach(string name in new[] { "values","dates","times" })
      foreach(var label in Field<TextBlock[]>(window,name))Check(label.Text=="—","initial "+name+" must show an unknown placeholder");
    Known(window);
    Apply(window,Row("5 ч","—","—","—","","unknown"),Row("Нед.","—","—","—","","unknown"));
    foreach(string name in new[] { "values","dates","times" })
      foreach(var label in Field<TextBlock[]>(window,name))Check(label.Text=="—",name+" must clear the previous known value when unknown");
    foreach(var label in Field<TextBlock[]>(window,"markers"))Check(label.Text=="","unknown must clear stale markers");
    AssertReadableColor(window,0,"#B1B2B5");AssertReadableColor(window,1,"#B1B2B5");
    Apply(window,new Dictionary<string,object> { {"period","5 ч"},{"tone","unknown"} },new Dictionary<string,object> { {"period","Нед."},{"tone","unknown"} });
    foreach(string name in new[] { "values","dates","times" })
      foreach(var label in Field<TextBlock[]>(window,name))Check(label.Text=="","missing "+name+" must not fabricate a quota or reset");
    Console.WriteLine("PASS native unknown: initial, transition and absent data never invent quota/reset values");
  }
  static void ProtocolTest(OverlayWindow window) {
    Invoke(window,"SetCompact",false);
    // Exercise the production line reader with redirected UTF-8 stdin without
    // calling the production entry point, mutex, Loaded handler, or tray setup.
    Console.SetIn(new StreamReader(Console.OpenStandardInput(),new UTF8Encoding(false,true)));
    var frame=new DispatcherFrame();bool closed=false,timedOut=false;
    window.Closed+=delegate {closed=true;frame.Continue=false;};
    var deadline=new DispatcherTimer { Interval=TimeSpan.FromSeconds(5) };
    deadline.Tick+=delegate {timedOut=true;frame.Continue=false;};deadline.Start();
    try { Invoke(window,"StartInput");Dispatcher.PushFrame(frame); }
    finally {deadline.Stop();}
    Check(!timedOut,"production line input must close promptly at EOF");
    Check(closed,"production line input must close its unshown window at EOF");
    var periods=Field<TextBlock[]>(window,"periods");var markers=Field<TextBlock[]>(window,"markers");
    Check(periods[0].Text=="5 ч" && periods[1].Text=="Нед.","UTF-8 NDJSON must preserve Cyrillic periods from its final line");
    Check(markers[0].Text=="устар." && markers[1].Text=="устар.","UTF-8 NDJSON must preserve Cyrillic stale markers");
    Check(Field<TextBlock[]>(window,"values")[0].Text=="100%" && Field<TextBlock[]>(window,"times")[1].Text=="23:59","line input must apply the second complete message");
    Console.WriteLine("PASS native protocol: multiple Unicode NDJSON lines apply and EOF closes the unshown window");
  }
  static void AssertFullPresentation(OverlayWindow window) {
    var panel=Field<Border>(window,"panel");
    Check(Math.Abs(panel.Height-Layout.HeightForMode("full",false,false,Field<int>(window,"staleRowCount")))<0.01,"full mode must restore the height allocated for text and bars");
    Check(panel.Padding==new Thickness(3,0,3,7),"full mode must restore its original panel padding");
    foreach(string name in new[] { "periods","values","dates","times","markers" })
      foreach(var label in Field<TextBlock[]>(window,name))Check(label.Visibility==(name=="markers"?Visibility.Collapsed:Visibility.Visible),"full mode must restore populated "+name);
    foreach(var label in Field<TextBlock[]>(window,"values"))Check(label.FontSize==16 && label.FontWeight==FontWeights.SemiBold,"full quota font must remain 16 DIP semibold");
    foreach(var label in Field<TextBlock[]>(window,"dates"))Check(label.FontSize==10.5 && label.FontWeight==FontWeights.Normal,"full mode must restore both original date fonts");
    foreach(var label in Field<TextBlock[]>(window,"times"))Check(label.FontSize==11.5 && label.FontWeight==FontWeights.Bold,"full mode must restore both bold time fonts");
    Check((Field<TextBlock>(window,"staleLabel").Visibility==Visibility.Visible)==(Field<int>(window,"staleRowCount")>0),"full mode uses one common stale header");
  }
  static void AssertCompactPresentation(OverlayWindow window) {
    var panel=Field<Border>(window,"panel");
    Check(Math.Abs(panel.Height-Layout.HeightForMode("compact",false,false,Field<int>(window,"staleRowCount")))<0.01,"compact mode must use a 100 DIP panel");
    bool bars=Field<Border[]>(window,"progressTracks")[0].Visibility==Visibility.Visible;
    Check(panel.Padding==new Thickness(3,0,3,7),"compact padding must fit the selected graphics without shrinking text");
    foreach(var label in Field<TextBlock[]>(window,"periods"))Check(label.Visibility==Visibility.Collapsed,"compact mode must hide both period labels");
    foreach(var label in Field<TextBlock[]>(window,"markers"))Check(label.Visibility==Visibility.Collapsed,"compact mode must hide the duplicate row stale markers");
    Check(Field<TextBlock[]>(window,"dates")[0].Visibility==Visibility.Collapsed,"compact mode must hide the five-hour reset date");
    Check(Field<TextBlock[]>(window,"times")[1].Visibility==Visibility.Collapsed,"compact mode must hide the weekly reset time");
    foreach(var label in Field<TextBlock[]>(window,"values"))Check(label.Visibility==Visibility.Visible && label.FontSize==16 && label.FontWeight==FontWeights.SemiBold,"compact quota values must keep their full 16 DIP semibold font");
    var time=Field<TextBlock[]>(window,"times")[0];var date=Field<TextBlock[]>(window,"dates")[1];
    Check(time.Visibility==Visibility.Visible && time.FontSize==11.5 && time.FontWeight==FontWeights.Bold,"compact top reset time must remain 11.5 DIP bold");
    Check(date.Visibility==Visibility.Visible && date.FontSize==11.5 && date.FontWeight==FontWeights.Bold,"compact weekly reset date must be 11.5 DIP bold");
    var stack=panel.Child as Grid;Check(stack!=null,"panel must expose its real arranged content");
    Border divider=Field<Border>(window,"divider");
    Check(divider!=null && divider.Margin.Top==4 && divider.Margin.Bottom==4,"compact divider spacing must fit the selected graphics");
  }
  static void AssertCompactFits(OverlayWindow window) {
    var panel=Field<Border>(window,"panel");
    panel.Measure(new Size(46,panel.Height));panel.Arrange(new Rect(0,0,46,panel.Height));panel.UpdateLayout();
    var visible=new List<TextBlock> {Field<TextBlock[]>(window,"values")[0],Field<TextBlock[]>(window,"times")[0],Field<TextBlock[]>(window,"values")[1],Field<TextBlock[]>(window,"dates")[1]};
    var stale=Field<TextBlock>(window,"staleLabel");if(stale.Visibility==Visibility.Visible)visible.Add(stale);
    double left=panel.Padding.Left+panel.BorderThickness.Left,right=46-panel.Padding.Right-panel.BorderThickness.Right;
    double top=panel.Padding.Top+panel.BorderThickness.Top,bottom=panel.Height-panel.Padding.Bottom-panel.BorderThickness.Bottom;
    foreach(var label in visible) {
      Check(label.ActualWidth>0 && label.ActualHeight>0,"each compact label must occupy real layout space");
      Rect bounds=label.TransformToAncestor(panel).TransformBounds(new Rect(new Point(0,0),label.RenderSize));
      Check(bounds.Left>=left-0.01 && bounds.Right<=right+0.01 && bounds.Top>=top-0.01 && bounds.Bottom<=bottom+0.01,
        "compact label '"+label.Text+"' must fit actual padded 46 x 100 DIP content bounds; actual "+bounds);
      var text=new FormattedText(label.Text,CultureInfo.GetCultureInfo("ru-RU"),label.FlowDirection,new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch),label.FontSize,label.Foreground);
      Check(text.WidthIncludingTrailingWhitespace<=label.ActualWidth+0.01,"compact label '"+label.Text+"' must fit at its unchanged font size");
    }
    double previousBottom=top;
    for(int i=0;i<4;i++) {
      Rect bounds=visible[i].TransformToAncestor(panel).TransformBounds(new Rect(new Point(0,0),visible[i].RenderSize));
      Check(bounds.Top>=previousBottom-0.01,"compact values and reset labels must stay in top-to-bottom order without overlap");previousBottom=bounds.Bottom;
    }
  }
  static void CompactTest(OverlayWindow window) {
    Check(Field<bool>(window,"preferCompact"),"missing settings must default to compact mode");
    Known(window);AssertCompactPresentation(window);AssertCompactFits(window);
    var values=Field<TextBlock[]>(window,"values");var times=Field<TextBlock[]>(window,"times");var dates=Field<TextBlock[]>(window,"dates");
    Check(values[0].Text=="100%" && times[0].Text=="23:59","compact top must show the five-hour value and reset time");
    Check(values[1].Text=="100%" && dates[1].Text=="31.12","compact bottom must show the weekly value and reset date");
    var stale=Field<TextBlock>(window,"staleLabel");
    Check(stale.Visibility==Visibility.Visible && stale.Text.IndexOf("устар",StringComparison.OrdinalIgnoreCase)>=0,"compact stale data must show one explicit shared stale label");
    Apply(window,Row("5 ч","10%","23.10","19:55","","critical"),Row("Нед.","30%","29.10","21:10","устар.","warning"));
    AssertReadableColor(window,0,"#E6A0A1");AssertReadableColor(window,1,"#E3B382");
    Check(ColorOf(dates[1].Foreground)==ParseColor("#E3B382"),"visible compact weekly reset date must preserve its warning colour");
    Check(stale.Visibility==Visibility.Visible,"weekly-only stale data must keep the shared compact indication");
    Apply(window,Row("5 ч","10%","23.10","19:55","устар.","critical"),Row("Нед.","30%","29.10","21:10","","warning"));
    Check(stale.Visibility==Visibility.Visible,"five-hour-only stale data must keep the shared compact indication");
    Apply(window,Row("5 ч","—","—","—","","unknown"),Row("Нед.","—","—","—","","unknown"));
    Check(values[0].Text=="—" && values[1].Text=="—" && times[0].Text=="—" && dates[1].Text=="—","compact unknown data must clear the previous quota and reset");
    Check(stale.Visibility==Visibility.Collapsed,"unknown current data must remove an earlier compact stale indication");
    AssertReadableColor(window,0,"#B1B2B5");AssertReadableColor(window,1,"#B1B2B5");
    AssertCompactPresentation(window);AssertCompactFits(window);
    Console.WriteLine("PASS native compact: 100% values, top reset time, weekly reset date and shared stale status fit real 46 x 100 DIP bounds");
  }
  static bool SavedCompact(string directory) {
    string file=Path.Combine(directory,"settings.json");Check(File.Exists(file),"click must persist settings.json beside the state file");
    var settings=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file)) as Dictionary<string,object>;
    Check(settings!=null && settings.ContainsKey("compact") && settings["compact"] is bool,"settings must store compact as a JSON boolean");return (bool)settings["compact"];
  }
  static void ClickPanel(OverlayWindow window) {
    var click=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left) { RoutedEvent=UIElement.MouseLeftButtonUpEvent };
    Field<Border>(window,"panel").RaiseEvent(click);AssertUnshown(window);
  }
  static void ToggleTest(ref OverlayWindow window,string directory) {
    Invoke(window,"SelectOrientation","vertical");
    Method("ToggleMode");Known(window);AssertCompactPresentation(window);
    ClickPanel(window);Check(Field<string>(window,"presentationMode")=="ultra" && SavedCompact(directory),"first click from compact must select and persist ultra");
    ClickPanel(window);Check(!Field<bool>(window,"preferCompact") && !SavedCompact(directory),"next panel click must prefer full mode and persist false");AssertFullPresentation(window);
    // Close each constructor's hook/timer/stop wait before opening the next instance.
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));AssertUnshown(window);
    Check(!Field<bool>(window,"preferCompact"),"a reconstructed window must restore the user's full preference");AssertFullPresentation(window);
    Known(window);ClickPanel(window);Check(Field<bool>(window,"preferCompact") && SavedCompact(directory),"second panel click must prefer compact mode and persist true");AssertCompactPresentation(window);AssertCompactFits(window);
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));AssertUnshown(window);
    Check(Field<bool>(window,"preferCompact"),"a reconstructed window must restore the user's compact preference");Known(window);AssertCompactPresentation(window);
    Console.WriteLine("PASS native toggle: routed panel clicks preserve full and compact preferences across window reconstruction");
  }
  static void SettingsTest(ref OverlayWindow window,string directory) {
    string[] fixtures={"{broken", "{}", "{\"compact\":\"false\"}", "{\"compact\":null}", "null"};
    foreach(string fixture in fixtures) {
      window.Close();File.WriteAllText(Path.Combine(directory,"settings.json"),fixture);
      window=NewWindow(Path.Combine(directory,"state.json"));AssertUnshown(window);
      Check(Field<bool>(window,"preferCompact"),"invalid or missing compact setting must safely default to compact: "+fixture);Known(window);AssertCompactPresentation(window);
    }
    Console.WriteLine("PASS native settings: malformed JSON, absent compact, string, null field and null document default to compact");
  }
  static void InputTest(OverlayWindow window) {
    var method=Method("WindowProc");
    object[] hit={IntPtr.Zero,0x84,IntPtr.Zero,IntPtr.Zero,false};var result=(IntPtr)method.Invoke(window,hit);
    Check((bool)hit[4] && result==new IntPtr(1),"overlay must return HTCLIENT so its own panel receives clicks");
    object[] activate={IntPtr.Zero,0x21,IntPtr.Zero,IntPtr.Zero,false};result=(IntPtr)method.Invoke(window,activate);
    Check((bool)activate[4] && result==new IntPtr(3),"panel clicks must return MA_NOACTIVATE and preserve the foreground application");
    Known(window);
    Console.WriteLine("PASS native input: panel hit testing accepts its own clicks without activating the overlay");
  }
  static void StylesTest(OverlayWindow window) {
    // Create only our own hidden HWND: never enumerate, read or send input to an external window.
    IntPtr handle=new WindowInteropHelper(window).EnsureHandle();AssertUnshown(window,true);
    Check(handle!=IntPtr.Zero && Field<IntPtr>(window,"hwnd")==handle,"source initialization must attach to the overlay's own hidden HWND");
    long style=Native.GetWindowLongPtr(handle,-20).ToInt64();
    Check((style&0x08000000L)!=0,"overlay must retain WS_EX_NOACTIVATE");
    Check((style&0x00000080L)!=0,"overlay must remain a tool window");
    Check((style&0x00000020L)==0,"overlay must remove WS_EX_TRANSPARENT so real native clicks can reach its panel");
    Check(!window.ShowActivated && !window.ShowInTaskbar,"clickable overlay must preserve nonactivating taskbar-free window flags");
    Invoke(window,"SavePreview");
    Console.WriteLine("PASS native styles: own hidden HWND accepts clicks while retaining nonactivating tool-window styles");
  }
  static void TooltipTest(OverlayWindow window) {
    Known(window);
    var panel=Field<Border>(window,"panel");
    Check(panel.ToolTip==null,"panel hover must never show a redundant tooltip");
    Check(!ToolTipService.GetIsEnabled(panel),"panel hover tooltips must stay disabled");
    Invoke(window,"ToggleMode");Known(window);
    Check(panel.ToolTip==null && !ToolTipService.GetIsEnabled(panel),"switching full/compact or receiving data must not recreate the tooltip");
    Console.WriteLine("PASS native tooltip: no panel hover popup in either mode or after quota refresh");
  }
  static void MenuClick(MenuItem item) {
    typeof(MenuItem).GetMethod("OnClick",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(item,null);
    PumpDispatcher();
  }
  static void PumpDispatcher() {
    var frame=new DispatcherFrame();
    Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate {frame.Continue=false;}));
    Dispatcher.PushFrame(frame);
  }
  static void ProgressTest(OverlayWindow window) {
    Invoke(window,"SetCompact",false);
    Apply(window,Row("5 ч","30%","25.10","06:13","","warning"),Row("Нед.","10%","31.10","20:10","","critical"));
    var tracks=Field<Border[]>(window,"progressTracks");var fills=Field<Border[]>(window,"progressFills");
    Check(tracks[0].Visibility==Visibility.Visible && tracks[1].Visibility==Visibility.Visible,"full mode must show two bars");
    Check(Math.Abs(fills[0].Width/tracks[0].Width-.30)<.001 && Math.Abs(fills[1].Width/tracks[1].Width-.10)<.001,"bars must represent each remaining fraction");
    Check(ColorOf(fills[0].Background)==ParseColor("#E3B382") && ColorOf(fills[1].Background)==ParseColor("#E6A0A1"),"each bar must apply its own threshold colour");
    var panel=Field<Border>(window,"panel");panel.Measure(new Size(Layout.PanelWidth,Layout.PanelHeight));panel.Arrange(new Rect(0,0,Layout.PanelWidth,Layout.PanelHeight));panel.UpdateLayout();
    for(int i=0;i<2;i++) {
      Rect bar=tracks[i].TransformToAncestor(panel).TransformBounds(new Rect(new Point(0,0),tracks[i].RenderSize));
      Rect time=Field<TextBlock[]>(window,"times")[i].TransformToAncestor(panel).TransformBounds(new Rect(new Point(0,0),Field<TextBlock[]>(window,"times")[i].RenderSize));
      Check(bar.Top>=time.Bottom && bar.Bottom<=panel.ActualHeight-5,"bars must fit below the reset times");
    }
    MenuClick(Field<MenuItem>(window,"fullOutlineItem"));Invoke(window,"SetCompact",true);
    var outline=Field<System.Windows.Shapes.Path>(window,"progressOutline");
    Check(outline.Visibility==Visibility.Visible && tracks[0].Visibility==Visibility.Collapsed && tracks[1].Visibility==Visibility.Collapsed,"compact uses only the frame indicator");
    Check(ColorOf(outline.Stroke)==ParseColor("#E3B382"),"default outline must use five-hour quota");
    MenuClick(Field<MenuItem>(window,"weeklyProgressItem"));
    Check(Field<string>(window,"contourWindow")=="weekly" && ColorOf(outline.Stroke)==ParseColor("#E6A0A1"),"weekly selection must change the outline data and colour");
    Apply(window,Row("5 ч","100%","25.10","06:13","","normal"),Row("Нед.","0%","31.10","20:10","","critical"));
    Check(!outline.Data.IsEmpty() && Math.Abs(outline.Data.Bounds.Bottom-(Layout.CompactHeight-1.25))<.1 && ColorOf(outline.Stroke)==ParseColor("#E6A0A1"),"exhausted weekly quota must show a complete red outline");
    Apply(window,Row("5 ч","—","—","—","","unknown"),Row("Нед.","—","—","—","","unknown"));
    Check(outline.Data.IsEmpty() && fills[0].Width==0 && fills[1].Width==0,"unknown quota cannot appear as full progress");
    Known(window);Check(outline.Opacity<1,"stale known quota must dim the outline");
    Console.WriteLine("PASS native progress: remaining bars, selected contour, thresholds, unknown and stale state");
  }
  static void ProgressSettingsTest(ref OverlayWindow window,string directory) {
    File.WriteAllText(Path.Combine(directory,"settings.json"),"{\"compact\":true,\"externalPreference\":\"keep\"}");
    Check(Field<Border>(window,"panel").ContextMenu!=null,"panel must expose its settings by right click");
    MenuClick(Field<MenuItem>(window,"fullOffItem"));
    Check(!Field<bool>(window,"showFullProgress") && !Field<bool>(window,"showCompactProgress") && !Field<bool>(window,"showUltraProgress"),"shared off must disable every contour");
    MenuClick(Field<MenuItem>(window,"weeklyProgressItem"));
    ClickPanel(window);
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));AssertUnshown(window);
    Check(!Field<bool>(window,"showFullProgress") && !Field<bool>(window,"showCompactProgress") && Field<string>(window,"contourWindow")=="weekly","all three settings must survive mode changes and reconstruction");
    var saved=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(directory,"settings.json"))) as Dictionary<string,object>;
    Check(Convert.ToString(saved["externalPreference"])=="keep","indicator settings must preserve other stored preferences");
    Check(Convert.ToString(saved["indicatorMode"])=="off","the shared mode must be stored explicitly");
    MenuClick(Field<MenuItem>(window,"fullBothItem"));MenuClick(Field<MenuItem>(window,"weeklyProgressItem"));
    Check(Field<MenuItem>(window,"weeklyProgressItem").IsChecked && !Field<MenuItem>(window,"shortProgressItem").IsChecked,"selected radio option cannot turn itself off");
    Check(Field<bool>(window,"showFullProgress") && Field<bool>(window,"showCompactProgress") && Field<bool>(window,"showUltraProgress"),"shared both must enable every contour");
    Known(window);Console.WriteLine("PASS native progress-settings: shared indicator persistence and exclusive shared contour source");
  }
  static void ContourTest(OverlayWindow window) {
    var type=typeof(OverlayWindow).Assembly.GetType("QuotaOverlay.ProgressGeometry");Check(type!=null,"rounded contour geometry must exist");
    var create=type.GetMethod("Create",BindingFlags.Public|BindingFlags.Static);
    foreach(double fraction in new[]{.25,.5,.75,1.0}) {
      var geometry=(PathGeometry)create.Invoke(null,new object[]{46.0,100.0,fraction});Point start,tangent,end;
      geometry.GetPointAtFractionLength(0,out start,out tangent);geometry.GetPointAtFractionLength(1,out end,out tangent);
      Check(Math.Abs(start.X-23)<.1 && Math.Abs(start.Y-1.25)<.1,"contour must start at top centre");
      Point expected=fraction==.25?new Point(44.75,50):fraction==.5?new Point(23,98.75):fraction==.75?new Point(1.25,50):new Point(23,1.25);
      Check((end-expected).Length<.15,"clockwise fraction endpoint must match right/bottom/left/top: "+fraction+" actual "+end);
      Check(geometry.Bounds.Left>=1.2 && geometry.Bounds.Top>=1.2 && geometry.Bounds.Right<=44.8 && geometry.Bounds.Bottom<=98.8,"contour must remain within the rounded frame");
    }
    Check(((Geometry)create.Invoke(null,new object[]{46.0,100.0,0.0})).IsEmpty(),"zero geometric length must draw no segment");
    Check(((Geometry)create.Invoke(null,new object[]{46.0,100.0,Double.NaN})).IsEmpty(),"unknown quota must draw no contour");
    Known(window);Console.WriteLine("PASS native contour: clockwise length follows the actual rounded perimeter at all quadrants");
  }
  static void MenuActionsTest(OverlayWindow window) {
    Known(window);var menu=Field<ContextMenu>(window,"optionsMenu");
    foreach(string header in new[]{"Обновить данные","Приостановить обновление лимитов","Возобновить обновление лимитов","Остановить панель"}) {
      MenuItem found=null;foreach(object item in menu.Items) {
        var candidate=item as MenuItem;if(candidate!=null && Convert.ToString(candidate.Header)==header){found=candidate;break;}
      }
      Check(found!=null,"right-click menu must expose "+header);MenuClick(found);
    }
    Check(!Field<bool>(window,"paused") && Field<bool>(window,"closing"),"menu actions must resume updates and cooperatively close only this window");
    Console.WriteLine("PASS native menu-actions: real menu clicks send refresh, pause, resume and cooperative stop");
  }
  static void FullIndicatorTest(ref OverlayWindow window,string directory) {
    Check(Field<string>(window,"fullProgressMode")=="both","fresh installation must default to bars and outline");
    var fullSource=Field<MenuItem>(window,"contourSourceItem");
    Check(fullSource.IsEnabled && Convert.ToString(((MenuItem)fullSource.Parent).Tag)=="appearance","contour source remains explicitly available in appearance settings even with bars only");
    Apply(window,Row("5 ч","30%","25.10","06:13","","warning"),Row("Нед.","10%","31.10","20:10","","critical"));
    MenuClick(Field<MenuItem>(window,"fullOutlineItem"));MenuClick(Field<MenuItem>(window,"weeklyProgressItem"));
    Invoke(window,"SetCompact",false);
    var outline=Field<System.Windows.Shapes.Path>(window,"progressOutline");
    var tracks=Field<Border[]>(window,"progressTracks");
    Check(outline.Visibility==Visibility.Visible && Math.Abs(outline.Height-Layout.PanelHeight)<.01,"full outline must follow the full-height frame");
    Check(tracks[0].Visibility==Visibility.Collapsed && tracks[1].Visibility==Visibility.Collapsed,"full outline must replace both bars");
    Check(ColorOf(outline.Stroke)==ParseColor("#E6A0A1"),"full weekly outline must use weekly quota and threshold");
    Apply(window,Row("5 ч","30%","25.10","06:13","","warning"),Row("Нед.","100%","31.10","20:10","","normal"));
    Check(Math.Abs(outline.Data.Bounds.Bottom-(Layout.PanelHeight-1.25))<.1,"full contour geometry must reach the bottom of the tall frame");
    Apply(window,Row("5 ч","30%","25.10","06:13","","warning"),Row("Нед.","10%","31.10","20:10","","critical"));
    Check(Field<string>(window,"contourWindow")=="weekly" && Field<bool>(window,"showCompactProgress"),"shared contour source must not change the compact enable flag");
    Invoke(window,"SetCompact",true);
    Check(Math.Abs(outline.Height-Layout.CompactHeight)<.01 && ColorOf(outline.Stroke)==ParseColor("#E6A0A1"),"compact must keep the shared weekly source with compact geometry");
    Invoke(window,"SetCompact",false);MenuClick(Field<MenuItem>(window,"fullOffItem"));
    Check(outline.Visibility==Visibility.Collapsed && tracks[0].Visibility==Visibility.Collapsed,"off must hide all full-mode indicators");
    MenuClick(Field<MenuItem>(window,"fullProgressItem"));MenuClick(Field<MenuItem>(window,"fullProgressItem"));
    Check(Field<MenuItem>(window,"fullProgressItem").IsChecked && !Field<MenuItem>(window,"fullOutlineItem").IsChecked && !Field<MenuItem>(window,"fullOffItem").IsChecked,"full choice must remain exclusive, including a repeated click");
    Check(tracks[0].Visibility==Visibility.Visible && outline.Visibility==Visibility.Collapsed,"bars choice must restore both bars");
    MenuClick(Field<MenuItem>(window,"fullOutlineItem"));
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));AssertUnshown(window);
    Check(Field<string>(window,"fullProgressMode")=="outline" && Field<string>(window,"contourWindow")=="weekly","full mode and source must survive reconstruction");
    Check(Field<string>(window,"contourWindow")=="weekly","shared source must persist across modes");
    Known(window);Console.WriteLine("PASS native full-indicator: bars, off, full-size selectable contour and independent saved settings");
  }
  static void FullMigrationTest(ref OverlayWindow window,string directory) {
    window.Close();File.WriteAllText(Path.Combine(directory,"settings.json"),"{\"showFullProgress\":false,\"showCompactProgress\":false,\"compactProgressWindow\":\"weekly\"}");
    window=NewWindow(Path.Combine(directory,"state.json"));AssertUnshown(window);
    Check(Field<string>(window,"fullProgressMode")=="off" && !Field<bool>(window,"showCompactProgress"),"existing disabled preferences must stay disabled during migration");
    Check(Field<string>(window,"contourWindow")=="weekly","migration must preserve compact source");
    window.Close();File.WriteAllText(Path.Combine(directory,"settings.json"),"{\"fullProgressMode\":\"bad\",\"fullProgressWindow\":\"year\",\"showFullProgress\":true}");
    window=NewWindow(Path.Combine(directory,"state.json"));AssertUnshown(window);
    Check(Field<string>(window,"fullProgressMode")=="bars" && Field<string>(window,"contourWindow")=="short","invalid full preferences must fall back safely");
    window.Close();File.WriteAllText(Path.Combine(directory,"settings.json"),"{\"indicatorMode\":\"both\",\"fullProgressMode\":\"off\",\"showFullProgress\":false,\"showCompactProgress\":false}");
    window=NewWindow(Path.Combine(directory,"state.json"));AssertUnshown(window);
    Check(Field<string>(window,"fullProgressMode")=="both" && Field<bool>(window,"showCompactProgress") && Field<bool>(window,"showUltraProgress"),"valid shared mode must take precedence over old per-view fields");
    Known(window);Console.WriteLine("PASS native full-migration: legacy enable flags, safe fallback and shared preference precedence");
  }
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(int extended,string className,string name,uint style,int x,int y,int width,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr data);
  [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr handle);
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle,int command);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle,out Native.Rect rect);
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr handle,uint command);
  static bool IsAbove(IntPtr first,IntPtr second) {
    IntPtr current=GetWindow(second,3);int count=0;
    while(current!=IntPtr.Zero && count++<10000) {if(current==first)return true;current=GetWindow(current,3);}return false;
  }
  static void FocusPersistenceTest(OverlayWindow window) {
    // All simulated application/cover windows belong to this test process and
    // stay offscreen. Never click, activate or move external applications.
    Field<DispatcherTimer>(window,"tracker").Stop();
    var hook=Field<IntPtr>(window,"eventHook");if(hook!=IntPtr.Zero){Native.UnhookWinEvent(hook);typeof(OverlayWindow).GetField("eventHook",PrivateInstance).SetValue(window,IntPtr.Zero);}
    var matcher=typeof(OverlayWindow).GetField("targetMatcher",PrivateInstance);
    Check(matcher!=null,"tracker must allow an isolated target matcher for own-window acceptance");
    IntPtr target=IntPtr.Zero,cover=IntPtr.Zero;IntPtr foreground=Native.GetForegroundWindow();
    try {
      target=CreateWindowEx(0x08000080,"STATIC","Quota target fixture",0x90000000u,-32000,-32000,1100,1000,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
      cover=CreateWindowEx(0x08000080,"STATIC","Quota cover fixture",0x90000000u,-32000,-32000,1100,1000,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
      Check(target!=IntPtr.Zero&&cover!=IntPtr.Zero,"own application fixtures must exist");
      typeof(OverlayWindow).GetField("started",PrivateInstance).SetValue(window,true);
      Known(window);var handle=new WindowInteropHelper(window).EnsureHandle();
      long now=(long)(System.Diagnostics.Stopwatch.GetTimestamp()*1000.0/System.Diagnostics.Stopwatch.Frequency);
      Field<AppStartupGate>(window,"appStartup").Ready(target,true,now-4000);
      // The app also owns a topmost, click-through tool window with the same title.
      // Starting in the background must find the real window below it.
      var helper=CreateWindowEx(0x080000a8,"STATIC","Quota target fixture",0x90000000u,-32000,-32000,1100,1000,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
      try {
        Check(helper!=IntPtr.Zero&&IsAbove(helper,target),"transparent helper must be enumerated first");
        matcher.SetValue(window,new Func<IntPtr,bool>(candidate=>candidate==target||candidate==helper));
        typeof(OverlayWindow).GetField("target",PrivateInstance).SetValue(window,IntPtr.Zero);
        Invoke(window,"UpdatePlacement");
        Check(Field<IntPtr>(window,"target")==target,"background startup must ignore the transparent tool window");
      }finally{if(helper!=IntPtr.Zero)DestroyWindow(helper);}
      matcher.SetValue(window,new Func<IntPtr,bool>(delegate(IntPtr candidate){return candidate==target&&Native.IsWindowVisible(candidate);}));
      Native.SetWindowPos(target,IntPtr.Zero,-32000,-32000,1100,1000,0x10|0x40);
      Native.SetWindowPos(cover,IntPtr.Zero,-32000,-32000,1100,1000,0x10|0x40);
      Check(Native.GetForegroundWindow()!=target,"target fixture must remain inactive");
      foreach(string mode in new[]{"full","compact","ultra"}) {
        Invoke(window,"SelectMode",mode);Invoke(window,"UpdatePlacement");PumpDispatcher();
        Check(window.IsVisible&&Native.IsWindowVisible(handle),"visible ChatGPT must retain its panel after focus moves outside, in "+mode);
        Check(IsAbove(handle,target)&&IsAbove(cover,handle),"panel must sit above its target and below the covering application");
        Check((Native.GetWindowLongPtr(handle,-20).ToInt64()&8)==0,"normal target must not create a globally topmost panel");
      }
      // Ensure the covering fixture really is topmost even if Windows coalesces
      // an in-place Z-order change on the already foremost normal window.
      DestroyWindow(cover);
      cover=CreateWindowEx(0x08000088,"STATIC","Topmost cover fixture",0x90000000u,-32000,-32000,1100,1000,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
      Check(cover!=IntPtr.Zero&&(Native.GetWindowLongPtr(cover,-20).ToInt64()&8)!=0,"cover must be in the actual topmost band");
      Invoke(window,"UpdatePlacement");Check(IsAbove(cover,handle)&&(Native.GetWindowLongPtr(handle,-20).ToInt64()&8)==0,"unrelated topmost windows must stay above the normal panel");
      Native.SetWindowPos(target,new IntPtr(-1),-32000,-32000,1100,1000,0x10|0x40);
      Invoke(window,"UpdatePlacement");Check(IsAbove(handle,target)&&(Native.GetWindowLongPtr(handle,-20).ToInt64()&8)!=0,"a pinned target must keep its panel in the same topmost band");
      Native.SetWindowPos(target,new IntPtr(-2),-32000,-32000,1100,1000,0x10|0x40);
      Invoke(window,"UpdatePlacement");Check(IsAbove(cover,handle)&&(Native.GetWindowLongPtr(handle,-20).ToInt64()&8)==0,"unpinning the target must demote the panel too");
      ShowWindow(target,7);Invoke(window,"UpdatePlacement");Check(!window.IsVisible,"minimizing the target must hide its panel");
      ShowWindow(target,4);Invoke(window,"UpdatePlacement");Check(window.IsVisible,"restoring the inactive target must restore the panel");
      Invoke(window,"TogglePaused");Check(!window.IsVisible,"pause must still hide the panel");Invoke(window,"TogglePaused");Check(window.IsVisible,"resume must restore an inactive visible panel");
      IntPtr owner=Native.GetWindowLongPtr(handle,-8);uint ownerProcess=0;if(owner!=IntPtr.Zero)Native.GetWindowThreadProcessId(owner,out ownerProcess);
      Check(owner==IntPtr.Zero||owner!=target&&ownerProcess==System.Diagnostics.Process.GetCurrentProcess().Id,"only WPF's own hidden owner is allowed; never attach to the target process");
      Check(Native.GetForegroundWindow()==foreground,"all placement updates must preserve actual user focus");
      DestroyWindow(target);target=IntPtr.Zero;Invoke(window,"UpdatePlacement");Check(!window.IsVisible,"closing the target must hide its panel");
      Console.WriteLine("PASS native focus-persistence: inactive visibility, covering windows, topmost bands, minimize/restore, pause and unchanged foreground");
    }finally{window.Hide();if(cover!=IntPtr.Zero)DestroyWindow(cover);if(target!=IntPtr.Zero)DestroyWindow(target);}
  }
  static void FloatingNativeTest(OverlayWindow window) {
    IntPtr target=IntPtr.Zero,foreground=Native.GetForegroundWindow();
    try {
      target=CreateWindowEx(0x08000080,"STATIC","Floating panel isolated target",0x90000000u,-32000,-32000,1200,1000,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
      Check(target!=IntPtr.Zero,"own target must exist");
      typeof(OverlayWindow).GetField("targetMatcher",PrivateInstance).SetValue(window,new Func<IntPtr,bool>(delegate(IntPtr candidate){return candidate==target&&Native.IsWindowVisible(candidate);}));
      typeof(OverlayWindow).GetField("target",PrivateInstance).SetValue(window,target);typeof(OverlayWindow).GetField("started",PrivateInstance).SetValue(window,true);
      Known(window);var handle=new WindowInteropHelper(window).EnsureHandle();
      long now=(long)(System.Diagnostics.Stopwatch.GetTimestamp()*1000.0/System.Diagnostics.Stopwatch.Frequency);Field<AppStartupGate>(window,"appStartup").Ready(target,true,now-4000);
      Invoke(window,"UpdatePlacement");Native.Rect pinnedBounds;GetWindowRect(handle,out pinnedBounds);
      typeof(OverlayWindow).GetField("floatingX",PrivateInstance).SetValue(window,(double?).5);typeof(OverlayWindow).GetField("floatingY",PrivateInstance).SetValue(window,(double?).5);
      Invoke(window,"SelectOrientation","vertical");PumpDispatcher();Native.Rect unpinnedBounds;GetWindowRect(handle,out unpinnedBounds);
      double dpi=Native.GetDpiForWindow(target)/96.0;
      var restored=Layout.PlaceFloating(-32000,-32000,1200,1000,dpi,"compact",.5,.5);
      Check(Math.Abs(restored.X-unpinnedBounds.Left)<=1&&Math.Abs(restored.Y-unpinnedBounds.Top)<=1,"unpin restores the saved floating coordinates");
      Invoke(window,"MoveSidebarTo",-31400.0,-31500.0);PumpDispatcher();
      Native.Rect bounds;GetWindowRect(handle,out bounds);Check(Math.Abs(bounds.Left+31400)<=1&&Math.Abs(bounds.Top+31500)<=1,"native HWND must follow two-axis drag");
      foreach(int height in new[]{1000,420,750}) {
        Native.SetWindowPos(target,IntPtr.Zero,-31000,-31000,800,height,0x10|0x4|0x40);Invoke(window,"SyncTargetFrame");PumpDispatcher();
        Native.Rect client;var origin=new Native.Point();Native.GetClientRect(target,out client);Native.ClientToScreen(target,ref origin);GetWindowRect(handle,out bounds);
        var expected=Layout.PlaceFloating(origin.X,origin.Y,client.Right,client.Bottom,Native.GetDpiForWindow(target)/96.0,Field<string>(window,"preferredMode"),Field<double?>(window,"floatingX"),Field<double?>(window,"floatingY"),false,false,Field<int>(window,"staleRowCount"));
        Check(window.IsVisible&&Math.Abs(bounds.Left-Math.Round(expected.X))<=1&&Math.Abs(bounds.Top-Math.Round(expected.Y))<=1,"native movement and resize must retain client-relative free position");
        Check(bounds.Left>=origin.X&&bounds.Top>=origin.Y&&bounds.Right<=origin.X+client.Right&&bounds.Bottom<=origin.Y+client.Bottom,"native panel must stay inside client bounds");
      }
      GetWindowRect(handle,out bounds);int bottom=bounds.Bottom;
      Invoke(window,"SelectMode","ultra");PumpDispatcher();GetWindowRect(handle,out bounds);Check(Math.Abs(bounds.Bottom-bottom)<=1,"floating view changes must preserve the lower edge");
      Check(Native.GetForegroundWindow()==foreground,"free drag and resize must not steal focus");
      ShowWindow(target,7);Invoke(window,"UpdatePlacement");Check(!window.IsVisible,"floating panel must hide when ChatGPT minimizes");
      ShowWindow(target,4);Invoke(window,"UpdatePlacement");Check(window.IsVisible,"floating panel must return with ChatGPT");
      Native.SetWindowPos(target,IntPtr.Zero,-31000,-31000,1200,1200,0x10|0x4|0x40);Invoke(window,"SyncTargetFrame");
      Invoke(window,"SelectHeaderPlacement","menu");PumpDispatcher();GetWindowRect(handle,out bounds);
      var targetOrigin=new Native.Point();Native.ClientToScreen(target,ref targetOrigin);Check(Math.Abs(bounds.Left-targetOrigin.X-374*Native.GetDpiForWindow(target)/96.0)<=1,"repinning must return native panel to the menu bar");
      Invoke(window,"SetShowResets",true);Invoke(window,"SetShowCredits",true);
      double topY=targetOrigin.Y+3*dpi;
      Invoke(window,"MoveSidebarTo",targetOrigin.X+500*dpi,targetOrigin.Y+450.0);
      PumpDispatcher();GetWindowRect(handle,out bounds);
      Check(Math.Abs(bounds.Left-targetOrigin.X-500*dpi)<=1&&Math.Abs(bounds.Top-topY)<=1,"top bar drag follows only the horizontal axis");
      Invoke(window,"MoveSidebarTo",targetOrigin.X+1600.0,targetOrigin.Y-140.0);
      PumpDispatcher();GetWindowRect(handle,out bounds);
      Check(Math.Abs(bounds.Right-(targetOrigin.X+1200-146*dpi))<=1&&Math.Abs(bounds.Top-topY)<=1,"drag clamps before system buttons");
      typeof(OverlayWindow).GetField("sidebarPointer",PrivateInstance).SetValue(window,true);
      typeof(OverlayWindow).GetField("sidebarDragged",PrivateInstance).SetValue(window,true);
      var badge=(UIElement)((QuotaVisualHost)window.Content).Child;
      badge.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonUpEvent});
      Check(Field<string>(window,"headerMode")=="full"&&Field<double?>(window,"topBarPosition")==1,"drag release must not cycle size");
      Invoke(window,"SelectHeaderPlacement","chat");
      Invoke(window,"MoveSidebarTo",targetOrigin.X+200.0,targetOrigin.Y+22.0);
      PumpDispatcher();GetWindowRect(handle,out bounds);
      Check(Math.Abs(bounds.Left-targetOrigin.X-197*dpi)<=1,"chat title keeps its own anchor");
      Invoke(window,"SelectHeaderPlacement","menu");PumpDispatcher();GetWindowRect(handle,out bounds);
      Check(Math.Abs(bounds.Right-(targetOrigin.X+1200-146*dpi))<=1,"returning to the top bar restores the saved offset");
      MenuClick(Field<List<MenuItem>>(window,"resetPositionItems").First());
      Check(Field<double?>(window,"topBarPosition")==null,"reset clears the horizontal offset");
      foreach(string row in new[]{"menu","chat"}) {
        Invoke(window,"SelectHeaderPlacement",row);
        foreach(int width in new[]{990,700,600,480,450,375,990}) {
          int pixels=(int)Math.Round(width*dpi);
          Native.SetWindowPos(target,IntPtr.Zero,-31000,-31000,pixels,900,0x10|0x4|0x40);
          Invoke(window,"SyncTargetFrame");PumpDispatcher();
          int space=width-(row=="menu"?520:323);
          Check(window.IsVisible==(space>=54),"hide only when no header fits in "+row+" at "+width);
          if(!window.IsVisible)continue;
          targetOrigin=new Native.Point();Native.ClientToScreen(target,ref targetOrigin);GetWindowRect(handle,out bounds);
          Check(Math.Abs(bounds.Left-targetOrigin.X-(row=="menu"?374:197)*dpi)<=1&&
            Math.Abs(bounds.Top-targetOrigin.Y-(row=="menu"?3:44)*dpi)<=1,"selected anchor survives resizing "+row+" width="+width+" scale="+dpi+" left="+(bounds.Left-targetOrigin.X)+" top="+(bounds.Top-targetOrigin.Y));
          Check(Math.Abs(bounds.Right-bounds.Left-(space>=374?374:space>=156?156:54)*dpi)<=1&&
            Math.Abs(bounds.Bottom-bounds.Top-30*dpi)<=1,"native header window resizes without clipping");
        }
      }
      Invoke(window,"SelectHeaderPlacement","free");PumpDispatcher();
      Invoke(window,"MoveSidebarTo",-30980.0,-30880.0);PumpDispatcher();
      GetWindowRect(handle,out bounds);
      Check(Math.Abs(bounds.Left+30980)<=1&&Math.Abs(bounds.Top+30880)<=1,"free horizontal drag follows both axes");
      foreach(string row in new[]{"free","menu","chat"}) {
        Invoke(window,"SelectHeaderPlacement",row);
        foreach(string expected in new[]{"compact","ultra","full"}) {
          var child=(UIElement)((QuotaVisualHost)window.Content).Child;
          child.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=UIElement.MouseLeftButtonUpEvent});
          PumpDispatcher();GetWindowRect(handle,out bounds);
          Check(Field<string>(window,"activeHeaderMode")==expected&&Field<string>(window,"headerMode")==expected,"cycle horizontal size by left click "+row+" "+expected);
          Check(Math.Abs(bounds.Right-bounds.Left-(expected=="full"?374:expected=="compact"?156:54)*dpi)<=1,"native width after click");
        }
      }
      Check(Native.GetForegroundWindow()!=handle,"restoring the fixture target must not activate the overlay");
      Console.WriteLine("PASS native floating-native: own HWND drag, resize, bottom anchor, minimize/restore, repin and focus preserved");
    }finally{window.Hide();if(target!=IntPtr.Zero)DestroyWindow(target);}
  }
  static bool FrameMatches(OverlayWindow window,IntPtr target,IntPtr overlay) {
    Native.Rect rect,bounds;var origin=new Native.Point();Native.GetClientRect(target,out rect);Native.ClientToScreen(target,ref origin);GetWindowRect(overlay,out bounds);
    var scale=Native.GetDpiForWindow(target)/96.0;
    var expected=window.readHeader(target,rect.Right,scale,"menu").Place(origin.X,origin.Y,rect.Right,rect.Bottom,scale,"full",224,156,54);
    return Math.Abs(bounds.Left-Math.Round(expected.X))<1&&Math.Abs(bounds.Top-Math.Round(expected.Y))<1&&Math.Abs(bounds.Right-bounds.Left-Math.Round(expected.Width))<1&&Math.Abs(bounds.Bottom-bounds.Top-Math.Round(expected.Height))<1;
  }
  static void MotionTest(OverlayWindow window,string directory) {
    Field<DispatcherTimer>(window,"tracker").Stop();
    var hook=Field<IntPtr>(window,"eventHook");if(hook!=IntPtr.Zero){Native.UnhookWinEvent(hook);typeof(OverlayWindow).GetField("eventHook",PrivateInstance).SetValue(window,IntPtr.Zero);}
    IntPtr target=IntPtr.Zero;IntPtr foreground=Native.GetForegroundWindow();
    try {
      target=CreateWindowEx(0x08000080,"STATIC","Quota rapid movement fixture",0x90000000u,-32000,-32000,1100,1000,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
      Check(target!=IntPtr.Zero,"own movement target must exist");
      typeof(OverlayWindow).GetField("targetMatcher",PrivateInstance).SetValue(window,new Func<IntPtr,bool>(delegate(IntPtr candidate){return candidate==target&&Native.IsWindowVisible(candidate);}));
      typeof(OverlayWindow).GetField("target",PrivateInstance).SetValue(window,target);typeof(OverlayWindow).GetField("started",PrivateInstance).SetValue(window,true);
      Known(window);var overlay=new WindowInteropHelper(window).EnsureHandle();
      long now=(long)(System.Diagnostics.Stopwatch.GetTimestamp()*1000.0/System.Diagnostics.Stopwatch.Frequency);Field<AppStartupGate>(window,"appStartup").Ready(target,true,now-4000);
      Invoke(window,"UpdatePlacement");PumpDispatcher();Check(window.IsVisible&&FrameMatches(window,target,overlay),"initial own frame must be aligned");
      string statePath=Path.Combine(directory,"state.json"),previewPath=Path.Combine(directory,"panel.png");File.WriteAllText(statePath,"hot-path-must-not-write-diagnostics");var oldPreview=new DateTime(2000,1,1,0,0,0,DateTimeKind.Utc);File.SetLastWriteTimeUtc(previewPath,oldPreview);
      var callback=Field<Native.EventProc>(window,"nativeEvent");callback(IntPtr.Zero,0xA,target,0,0,0,0);
      typeof(OverlayWindow).GetField("motionDeadline",PrivateInstance).SetValue(window,now-1);
      Check((bool)Method("MotionActive").Invoke(window,null),"interactive resizing must not fall back to the slow tracker when its first one-second deadline expires");
      for(int step=1;step<=40;step++) {
        Native.SetWindowPos(target,IntPtr.Zero,-32000+step*37,-32000+step*13,1100,1000,0x10|0x4|0x40);
        callback(IntPtr.Zero,0x800B,target,0,0,0,0);
        Check(FrameMatches(window,target,overlay),"location callback must align immediately without a queued 200ms follower, step "+step);
      }
      Check(File.ReadAllText(statePath)=="hot-path-must-not-write-diagnostics","motion callbacks must not serialize/write diagnostic state");
      Check(File.GetLastWriteTimeUtc(previewPath)==oldPreview,"motion callbacks must not render or save PNG previews");
      for(int step=1;step<=20;step++) {
        Native.SetWindowPos(target,IntPtr.Zero,-32000,-32000-step*3,1100,1000+step*3,0x10|0x4|0x40);
        callback(IntPtr.Zero,0x800B,target,-4,0,0,0);
        Check(FrameMatches(window,target,overlay),"client-area resize notifications must align each top-edge resize immediately, step "+step);
      }
      string startupPath=Path.Combine(directory,"startup.json");File.SetLastWriteTimeUtc(startupPath,oldPreview);
      Apply(window,Row("5 ч","53%","25.10","01:32","","normal"),Row("Нед.","62%","01.11","09:59","","normal"));
      Check(File.GetLastWriteTimeUtc(previewPath)==oldPreview&&File.GetLastWriteTimeUtc(startupPath)==oldPreview,"incoming quota updates must defer preview and startup diagnostic writes during a drag");
      Check(File.ReadAllText(statePath)=="hot-path-must-not-write-diagnostics","quota refresh must not reintroduce slow placement during dragging");
      Native.SetWindowPos(target,IntPtr.Zero,-30000,-31000,1100,1000,0x10|0x4|0x40);
      var deadline=DateTime.UtcNow.AddSeconds(1);while(!FrameMatches(window,target,overlay)&&DateTime.UtcNow<deadline){System.Threading.Thread.Sleep(2);PumpDispatcher();}
      Check(FrameMatches(window,target,overlay),"frame timer must fill gaps between native movement notifications");
      callback(IntPtr.Zero,0xB,target,0,0,0,0);Check(!Field<DispatcherTimer>(window,"motionTracker").IsEnabled,"end of drag must stop the high-frequency timer");
      PumpDispatcher();
      Check(File.GetLastWriteTimeUtc(previewPath)!=oldPreview&&File.GetLastWriteTimeUtc(startupPath)!=oldPreview,"deferred preview and diagnostics must flush after dragging ends");
      Check(File.ReadAllText(statePath).Contains("53%"),"deferred state must contain the latest quota received while dragging");
      Check(Native.GetForegroundWindow()==foreground,"following rapid movement must not activate any window");
      Console.WriteLine("PASS native motion: forty immediate frame moves, no hot-path disk/render work, movement timer fallback and unchanged foreground");
    }finally{window.Hide();if(target!=IntPtr.Zero)DestroyWindow(target);}
  }
  static int MotionFixture() {
    // Independent test-only process: it owns the target and never touches any
    // real application. Its offscreen native window has no activation rights.
    IntPtr target=CreateWindowEx(0x08000080,"STATIC","Quota external movement fixture",0x90000000u,-32000,-32000,1100,1000,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
    if(target==IntPtr.Zero)return 1;
    var dispatcher=Dispatcher.CurrentDispatcher;
    Console.WriteLine(target.ToInt64());Console.Out.Flush();
    var reader=new System.Threading.Thread(delegate() {
      string line;
      while((line=Console.ReadLine())!=null) {
        if(line=="quit")break;
        string[] parts=line.Split(',');int x=Int32.Parse(parts[0]),y=Int32.Parse(parts[1]);
        dispatcher.Invoke(new Action(delegate {
          Native.SetWindowPos(target,IntPtr.Zero,x,y,1100,1000,0x10|0x4|0x40);
          Console.WriteLine("moved");Console.Out.Flush();
        }));
      }
      dispatcher.BeginInvoke(new Action(delegate {dispatcher.InvokeShutdown();}));
    });reader.IsBackground=true;reader.Start();
    try {Dispatcher.Run();return 0;}finally{DestroyWindow(target);}
  }
  static void MotionHookTest(OverlayWindow window) {
    var child=new System.Diagnostics.Process {StartInfo=new System.Diagnostics.ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,"motion-fixture") {UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true}};
    IntPtr foreground=Native.GetForegroundWindow();Native.EventProc observer=null;
    try {
      Check(child.Start(),"own independent movement process must start");
      IntPtr target=new IntPtr(Int64.Parse(child.StandardOutput.ReadLine()));
      typeof(OverlayWindow).GetField("targetMatcher",PrivateInstance).SetValue(window,new Func<IntPtr,bool>(delegate(IntPtr candidate){return candidate==target&&Native.IsWindowVisible(candidate);}));
      typeof(OverlayWindow).GetField("target",PrivateInstance).SetValue(window,target);typeof(OverlayWindow).GetField("started",PrivateInstance).SetValue(window,true);
      Known(window);var overlay=new WindowInteropHelper(window).EnsureHandle();
      long now=(long)(System.Diagnostics.Stopwatch.GetTimestamp()*1000.0/System.Diagnostics.Stopwatch.Frequency);Field<AppStartupGate>(window,"appStartup").Ready(target,true,now-4000);
      Invoke(window,"UpdatePlacement");PumpDispatcher();
      int delivered=0;var production=Field<Native.EventProc>(window,"nativeEvent");
      observer=delegate(IntPtr hook,uint ev,IntPtr changed,int obj,int nested,uint thread,uint time) {
        if(changed==target&&obj==0&&nested==0)delivered++;
        production(hook,ev,changed,obj,nested,thread,time);
      };
      var registration=Native.SetWinEventHook(0x800B,0x800B,IntPtr.Zero,observer,(uint)child.Id,0,2);
      Check(registration!=IntPtr.Zero,"real skip-own-process location hook must register");
      typeof(OverlayWindow).GetField("locationHook",PrivateInstance).SetValue(window,registration);
      double maximumMs=0;
      for(int step=1;step<=20;step++) {
        int before=delivered;child.StandardInput.WriteLine((-32000+step*31)+","+(-32000+step*17));child.StandardInput.Flush();
        Check(child.StandardOutput.ReadLine()=="moved","independent own target must acknowledge movement");
        var elapsed=System.Diagnostics.Stopwatch.StartNew();
        do {PumpDispatcher();if(delivered>before&&FrameMatches(window,target,overlay))break;System.Threading.Thread.Sleep(1);}while(elapsed.ElapsedMilliseconds<500);
        Check(delivered>before&&FrameMatches(window,target,overlay),"real external WinEvent must reach production geometry path, move "+step);
        maximumMs=Math.Max(maximumMs,elapsed.Elapsed.TotalMilliseconds);
      }
      Check(Native.GetForegroundWindow()==foreground,"real hook movement must preserve the user's actual focus");
      Console.WriteLine("PASS native motion-hook: twenty real cross-process location events aligned; maximum observation "+maximumMs.ToString("F1",CultureInfo.InvariantCulture)+"ms after fixture acknowledgement");
    }finally {
      Invoke(window,"StopTracking");window.Hide();GC.KeepAlive(observer);
      if(child.Id!=0&&!child.HasExited){child.StandardInput.WriteLine("quit");child.StandardInput.Flush();if(!child.WaitForExit(2000))child.Kill();}
      child.Dispose();
    }
  }
  static void ResetsPanelTest(ref OverlayWindow window,string directory) {
    Known(window);Invoke(window,"SetupTrayMenu");
    Check(!Field<bool>(window,"showResets"),"extension is optional and preserves existing panel height");
    MenuClick(Field<MenuItem>(window,"showResetsItem"));
    var data=new Dictionary<string,object>{{"availableCount",3},{"date","07.11.2026"},{"time","00:53"},{"daysRemaining",1},{"tone","critical"},{"stale",false}};
    Invoke(window,"Apply",new Dictionary<string,object>{{"rows",new object[]{Row("5 ч","29%","07.11","04:19","","warning"),Row("Нед.","35%","12.11","00:28","","normal")}},{"resets",data}});
    foreach(string mode in new[]{"full","compact","ultra"}) {
      Invoke(window,"SelectMode",mode);
      var panel=Field<Border>(window,"panel");var block=Field<Border>(window,"resetsBlock");
      TextBlock count=Field<TextBlock>(window,"resetsPanelCount"),date=Field<TextBlock>(window,"resetsPanelDate"),time=Field<TextBlock>(window,"resetsPanelTime");
      double expected=Layout.HeightForMode(mode,true);
      Check(panel.Height==expected&&block.Visibility==Visibility.Visible,"reset extension increases the actual "+mode+" panel height");
      Check(count.Text.Contains("3")&&date.Text=="07.11"&&time.Text=="00:53","panel uses live reset count, nearest expiry date and time");
      Check(date.Visibility==(mode=="ultra"?Visibility.Collapsed:Visibility.Visible)&&time.Visibility==(mode=="full"?Visibility.Visible:Visibility.Collapsed),"each mode shows only its requested reset details");
      Check(ColorOf(count.Foreground)==ParseColor(ThemePalette.Dark.Critical),"reset expiration has its own critical colour");
      panel.Measure(new Size(46,expected));panel.Arrange(new Rect(0,0,46,expected));panel.UpdateLayout();
      foreach(var label in new[]{count,date,time})if(label.Visibility==Visibility.Visible) {
        var text=new FormattedText(label.Text,CultureInfo.GetCultureInfo("ru-RU"),label.FlowDirection,new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch),label.FontSize,label.Foreground);
        Check(text.WidthIncludingTrailingWhitespace<=label.ActualWidth+.01,"reset text fits the narrow "+mode+" panel");
        var bounds=label.TransformToAncestor(panel).TransformBounds(new Rect(new Point(),label.RenderSize));
        Check(bounds.Top>=0&&bounds.Bottom<panel.Height,"reset text stays within the panel");
      }
      MenuClick(Field<MenuItem>(window,"showResetsItem"));Check(block.Visibility==Visibility.Collapsed&&panel.Height==expected-block.Height+Layout.HeaderHeight(mode),"reset block can be hidden in "+mode);
      MenuClick(Field<MenuItem>(window,"showResetsItem"));
    }
    Check(Field<MenuItem>(window,"trayShowResetsItem").IsChecked,"tray shares the reset visibility preference");
    Invoke(window,"SelectTheme","light");Check(ColorOf(Field<TextBlock>(window,"resetsPanelCount").Foreground)==ParseColor(ThemePalette.Light.Critical),"extension follows live theme changes");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<bool>(window,"showResets"),"reset visibility survives restart");
    MenuClick(Field<MenuItem>(window,"showResetsItem"));window.Close();window=NewWindow(Path.Combine(directory,"state.json"));Check(!Field<bool>(window,"showResets"),"disabled preference survives restart");
    Console.WriteLine("PASS native resets-panel: optional inline extension, all modes, fitting, colour and persistence");
  }
  static Rect ContentBounds(FrameworkElement element,Visual ancestor) {return element.TransformToAncestor(ancestor).TransformBounds(new Rect(new Point(),element.RenderSize));}
  static void SpacingTest(OverlayWindow window) {
    Known(window);var freshHeights=new Dictionary<string,double>();var freshBars=new Dictionary<string,double[]>();
    foreach(string language in new[]{"ru","en"})foreach(bool stale in new[]{false,true})foreach(bool resets in new[]{false,true})foreach(bool credits in new[]{false,true})foreach(string mode in new[]{"full","compact","ultra"}) {
      Invoke(window,"SelectLanguage",language);Invoke(window,"SetShowResets",resets);Invoke(window,"SetShowCredits",credits);Invoke(window,"SelectMode",mode);
      Apply(window,Row("5 ч","100%","31.12","23:59",stale?"устар.":"","normal"),Row("Нед.","100%","31.12","23:59",stale?"устар.":"","normal"));
      var panel=Field<Border>(window,"panel");panel.Measure(new Size(46,panel.Height));panel.Arrange(new Rect(0,0,46,panel.Height));panel.UpdateLayout();
      string key=language+"/"+resets+"/"+credits+"/"+mode;if(!stale)freshHeights[key]=panel.ActualHeight;else Check(Math.Abs(panel.ActualHeight-freshHeights[key])<.01,"stale warning must not change panel height");
      var bars=Field<Border[]>(window,"progressTracks");if(!stale)freshBars[key]=new[]{ContentBounds(bars[0],panel).Y,ContentBounds(bars[1],panel).Y};else Check(Math.Abs(ContentBounds(bars[0],panel).Y-freshBars[key][0])<.01&&Math.Abs(ContentBounds(bars[1],panel).Y-freshBars[key][1])<.01,"stale label must not shift either quota row");double last=ContentBounds(bars[1],panel).Bottom;
      var footer=Field<TextBlock>(window,"staleLabel");Check((footer.Visibility==Visibility.Visible)==(stale&&mode!="ultra"),"one common header reflects stale state in every mode");
      if(stale&&mode!="ultra") {
        double offset=0;
        Check(Math.Abs(ContentBounds(footer,panel).Top-1-offset)<.05,"shared stale label uses the available gap above content");
        if(resets) {
          var count=Field<TextBlock>(window,"resetsPanelCount");
          Func<TextBlock,Rect> ink=delegate(TextBlock label){var text=new FormattedText(label.Text,CultureInfo.CurrentCulture,label.FlowDirection,new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch),label.FontSize,label.Foreground);return label.TransformToAncestor(panel).TransformBounds(text.BuildGeometry(new Point()).Bounds);};
          Check(ink(footer).Bottom+1<=ink(count).Top,"stale text must stay clear of the reset glyphs");
        }
      }
      var marker=Field<TextBlock[]>(window,"markers")[1];if(marker.Visibility==Visibility.Visible)last=Math.Max(last,ContentBounds(marker,panel).Bottom);
      Check(Math.Abs(panel.ActualHeight-last-8)<.05,"last visible content must leave exactly 8 DIP below it: "+mode+"/"+language+"/stale="+stale+", actual="+(panel.ActualHeight-last));
      if(mode=="ultra"&&!resets&&!credits)Check(Math.Abs(ContentBounds(bars[0],panel).Top-8)<.05,"bare ultra bars need the same 8 DIP clearance above and below, away from the rounded border; actual top="+ContentBounds(bars[0],panel).Top);
      if(mode!="ultra") {
        Rect separator=ContentBounds(Field<Border>(window,"divider"),panel);
        double gap=separator.Top-ContentBounds(bars[0],panel).Bottom;
        Check(gap>=3.99&&gap<=6.01,"quota divider gap stays compact (4 to 6 DIP) in "+mode+", actual="+gap);
      }
      if(credits) {
        var block=Field<Border>(window,"creditsBlock");var balance=Field<TextBlock>(window,"creditsPanelBalance");
        var caption=(FrameworkElement)Field<StackPanel>(window,"creditsStack").Children[0];
        var top=mode=="ultra"?ContentBounds(balance,block).Top:ContentBounds(caption,block).Top;
        var bottom=ContentBounds(balance,block).Bottom;
        Check(top>=2.99&&block.ActualHeight-block.BorderThickness.Bottom-bottom>=2.99,"credit content needs 3 DIP clearance on each side in "+mode);
      }
    }
    Console.WriteLine("PASS native spacing: 8 DIP bottom inset and safe separator/caption gaps, all modes, flags, languages and stale states");
  }
  static void CreditsPanelTest(ref OverlayWindow window,string directory) {
    Known(window);Invoke(window,"SetupTrayMenu");MenuClick(Field<MenuItem>(window,"showCreditsItem"));MenuClick(Field<MenuItem>(window,"showResetsItem"));
    foreach(string mode in new[]{"full","compact","ultra"}) {
      Invoke(window,"SelectMode",mode);
      var credit=new Dictionary<string,object>{{"balance","1234.5"},{"display","1.2k"},{"unlimited",false},{"tone","normal"},{"stale",false}};
      Invoke(window,"Apply",new Dictionary<string,object>{{"rows",new object[]{Row("5 ч","89%","07.11","05:28","","normal"),Row("Нед.","98%","14.11","00:23","","normal")}},{"credits",credit}});
      var panel=Field<Border>(window,"panel");var block=Field<Border>(window,"creditsBlock");var count=Field<TextBlock>(window,"creditsPanelBalance");
      Check(count.Text=="1.2k"&&block.Visibility==Visibility.Visible,"credits use server balance in every mode");
      var coin=Field<TextBlock>(window,"creditsPanelLabel");
      Check(coin.Text=="Кредиты"&&coin.Visibility==(mode=="ultra"?Visibility.Collapsed:Visibility.Visible)&&System.Windows.Automation.AutomationProperties.GetName(coin)=="Кредиты Codex","credits use a readable word label only in larger modes");
      Check(block.BorderThickness.Bottom==(mode=="ultra"?1:2)&&ColorOf(block.BorderBrush)==ParseColor(mode=="ultra"?ThemePalette.Dark.Divider:ThemePalette.Dark.Secondary)&&Field<Border>(window,"resetsBlock").BorderThickness.Bottom==1,"only full/compact quota boundaries are brighter and thicker");
      Check(block.ToolTip.ToString().Contains("1234.5")&&!count.Text.Contains("$"),"credit detail retains exact value without inventing API dollars");
      double expected=Layout.HeightForMode(mode,true,true);
      Check(panel.Height==expected,"both optional blocks contribute to "+mode+" placement");
      panel.Measure(new Size(46,expected));panel.Arrange(new Rect(0,0,46,expected));panel.UpdateLayout();
      var resetBounds=Field<Border>(window,"resetsBlock").TransformToAncestor(panel).TransformBounds(new Rect(new Point(),Field<Border>(window,"resetsBlock").RenderSize));
      var creditBounds=block.TransformToAncestor(panel).TransformBounds(new Rect(new Point(),block.RenderSize));
      var quotaBounds=Field<Border[]>(window,"progressTracks")[0].TransformToAncestor(panel).TransformBounds(new Rect(new Point(),Field<Border[]>(window,"progressTracks")[0].RenderSize));
      Check(creditBounds.Top>=resetBounds.Bottom&&creditBounds.Bottom<=quotaBounds.Top,"credits sit between resets and quota rows");
      var iconBounds=coin.TransformToAncestor(block).TransformBounds(new Rect(new Point(),coin.RenderSize));
      var countBounds=count.TransformToAncestor(block).TransformBounds(new Rect(new Point(),count.RenderSize));
      Check(mode=="ultra"?coin.RenderSize.Width==0&&coin.RenderSize.Height==0:iconBounds.Bottom<=countBounds.Top+.01,"ultra reserves no room for an icon while larger modes show C above the balance");
      foreach(string display in new[]{"300000","300k","123.4k","999.9k","-999.9k","1e-100"}) {
        credit["display"]=display;Invoke(window,"Apply",new Dictionary<string,object>{{"rows",new object[]{Row("5 ч","89%","07.11","05:28","","normal"),Row("Нед.","98%","14.11","00:23","","normal")}},{"credits",credit}});
        panel.Measure(new Size(46,expected));panel.Arrange(new Rect(0,0,46,expected));panel.UpdateLayout();
        var measured=new FormattedText(count.Text,CultureInfo.InvariantCulture,count.FlowDirection,new Typeface(count.FontFamily,count.FontStyle,count.FontWeight,count.FontStretch),count.FontSize,count.Foreground);
        Check(count.Text==display&&measured.WidthIncludingTrailingWhitespace<=count.ActualWidth+.01,"long credit balances fit without clipping in "+mode);
      }
      MenuClick(Field<MenuItem>(window,"showCreditsItem"));Check(block.Visibility==Visibility.Collapsed,"credit block can be hidden in every mode");MenuClick(Field<MenuItem>(window,"showCreditsItem"));
    }
    Invoke(window,"Apply",new Dictionary<string,object>{{"rows",new object[]{Row("5 ч","89%","07.11","05:28","","normal"),Row("Нед.","98%","14.11","00:23","","normal")}}});
    Check(Field<TextBlock>(window,"creditsPanelBalance").Text=="—","missing API/credit balance must not appear as zero");
    Invoke(window,"SelectMode","ultra");double freshHeight=Field<Border>(window,"panel").Height;
    Invoke(window,"Apply",new Dictionary<string,object>{{"stale",true},{"rows",new object[]{Row("5 ч","89%","07.11","05:28","устар.","normal"),Row("Нед.","98%","14.11","00:23","устар.","normal")}},{"credits",new Dictionary<string,object>{{"display","300k"},{"balance","300000"},{"tone","normal"},{"stale",true}}},{"resets",new Dictionary<string,object>{{"availableCount",2},{"stale",true}}}});
    Check(Field<TextBlock>(window,"staleLabel").Visibility==Visibility.Collapsed&&Field<Border>(window,"creditsBlock").Opacity<1&&Field<Border>(window,"resetsBlock").Opacity<1,"ultra shows stale credit/reset counts dimmed without adding a warning label");
    Check(Field<Border>(window,"panel").Height==freshHeight,"stale ultra text never enlarges its frame");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));Check(Field<bool>(window,"showCredits"),"credit visibility persists");
    Console.WriteLine("PASS native credits-panel: optional ordered block, all modes, precise tooltip, unknown and persistence");
  }
  static void ResetsTest(OverlayWindow window) {
    Known(window);var menu=Field<MenuItem>(window,"resetsItem");
    Check(!menu.IsCheckable&&menu.HasItems,"available resets must be an explicit submenu rather than a checkbox or dialog action");
    var entries=new object[]{new Dictionary<string,object>{{"date","30.11.2026"},{"time","23:17"},{"tone","warning"}},new Dictionary<string,object>{{"date","01.12.2026"},{"time","23:57"},{"tone","normal"}}};
    var resets=new Dictionary<string,object>{{"availableCount",2},{"entries",entries},{"detailsComplete",true},{"stale",false}};
    var message=new Dictionary<string,object>{{"rows",new object[]{Row("5 ч","89%","07.11","05:28","","normal"),Row("Нед.","98%","14.11","00:23","","normal")}},{"resets",resets}};
    Invoke(window,"Apply",message);
    var body=(StackPanel)((ScrollViewer)((MenuItem)menu.Items[0]).Header).Content;
    Check(body.Children.Count==3,"submenu lists every reset separately after the total");
    Check(((TextBlock)body.Children[1]).Text.Contains("1.")&&((TextBlock)body.Children[1]).Text.Contains("30.11.2026")&&((TextBlock)body.Children[1]).Text.Contains("23:17"),"first reset includes its own date and time");
    Check(((TextBlock)body.Children[2]).Text.Contains("2.")&&((TextBlock)body.Children[2]).Text.Contains("01.12.2026"),"second reset keeps its distinct expiration");
    Check(ColorOf(((TextBlock)body.Children[1]).Foreground)==ParseColor(ThemePalette.Dark.Warning),"each expiration has its own severity colour");
    var content=menu.Items[0];Invoke(window,"Apply",message);Check(Object.ReferenceEquals(content,menu.Items[0]),"unchanged polling must not rebuild an open submenu");
    Invoke(window,"SelectLanguage","en");Invoke(window,"SelectTheme","light");
    body=(StackPanel)((ScrollViewer)((MenuItem)menu.Items[0]).Header).Content;
    Check(((TextBlock)body.Children[1]).Text.Contains("Expires")&&ColorOf(((TextBlock)body.Children[1]).Foreground)==ParseColor(ThemePalette.Light.Warning),"submenu follows language and theme");
    resets["detailsComplete"]=false;Invoke(window,"Apply",message);
    body=(StackPanel)((ScrollViewer)((MenuItem)menu.Items[0]).Header).Content;
    Check(body.Children.Count==4&&((TextBlock)body.Children[3]).Text.Contains("unavailable"),"incomplete server lists must be identified rather than inventing entries");
    AssertUnshown(window);Console.WriteLine("PASS native resets: read-only ordered submenu, distinct dates, colours, themes and capped details");
  }
  static StackPanel UpdateBody(Window dialog) {
    return (StackPanel)((OverlayWindow.UpdateWindow)dialog).Body.Content;
  }
  static void CheckUpdateButtonContrast(Button button) {
    button.ApplyTemplate();
    Check(button.Template.FindName("ButtonSurface",button) is Border,"Windows theme must not replace the button surface on hover");
    Func<Color,double> luminance=colour=>0.2126*colour.ScR+0.7152*colour.ScG+0.0722*colour.ScB;
    double text=luminance(ColorOf(button.Foreground));
    foreach(var fill in new[]{button.Background,button.Resources["Quota.UpdateButtonHover"] as Brush,button.Resources["Quota.UpdateButtonPressed"] as Brush}){
      Check(fill is SolidColorBrush,"all button states have a themed fill");
      double background=luminance(ColorOf(fill));
      Check((Math.Max(text,background)+.05)/(Math.Min(text,background)+.05)>=4.5,"button text is readable on normal, hovered and pressed surfaces");
    }
  }
  static void UpdatesTest(OverlayWindow window) {
    Known(window);Window shown=null;string opened=null;
    var showProduction=Field<Action<Window>>(window,"showUpdateDialog");
    typeof(OverlayWindow).GetField("showUpdateDialog",PrivateInstance).SetValue(window,new Action<Window>(delegate(Window dialog){shown=dialog;}));
    typeof(OverlayWindow).GetField("openReleasePage",PrivateInstance).SetValue(window,new Action<string>(delegate(string url){opened=url;}));
    var dot=Field<System.Windows.Shapes.Ellipse>(window,"updateDot");
    var surface=Field<Grid>(window,"surface");
    var silentUpdate=new Dictionary<string,object>{{"state","available"},{"silent",true},{"currentVersion","1.8.3"},{"latestVersion","1.8.4"},{"url","https://github.com/MrBogomoll/chatgpt-limit-panel/releases/tag/v1.8.4"}};
    Check(dot.Visibility==Visibility.Collapsed,"no display before an update is confirmed");
    var dotSetting=Field<MenuItem>(window,"showUpdateDotItem");
    Check(dotSetting.IsChecked&&((MenuItem)dotSetting.Parent).Tag.ToString()=="settings","update dot is enabled by default and discoverable in Settings");
    Invoke(window,"ApplyUpdate",silentUpdate);
    MenuClick(dotSetting);
    Invoke(window,"ApplyUpdate",silentUpdate);
    Check(!dotSetting.IsChecked&&dot.Visibility==Visibility.Collapsed&&Field<bool>(window,"updateAvailable"),"disabling the dot does not discard update availability");
    Check(!(bool)Preferences.Read(Field<string>(window,"settingsFile"))["showUpdateDot"],"the off setting is saved");
    MenuClick(dotSetting);
    Check(dotSetting.IsChecked&&dot.Visibility==Visibility.Visible,"enabling the dot immediately reveals a known update");
    Invoke(window,"ApplyUpdate",new Dictionary<string,object>{{"state","current"},{"silent",true}});
    Check(dot.Width==3.5&&dot.Height==3.5&&dot.Margin.Left==6.25&&dot.Margin.Top==5.25&&!dot.IsHitTestVisible,"approved dot must sit in top left and must not intercept input");
    foreach(string mode in new[]{"full","compact","ultra"}){
      Invoke(window,"SetMode",mode);double height=surface.Height,width=surface.Width;
      Invoke(window,"ApplyUpdate",silentUpdate);
      Check(dot.Visibility==Visibility.Visible&&shown==null&&opened==null,"automatic availability only shows the dot");
      Check(surface.Height==height&&surface.Width==width,"dot does not change the panel size");
      Invoke(window,"ApplyUpdate",new Dictionary<string,object>{{"state","error"},{"silent",true}});
      Check(dot.Visibility==Visibility.Visible&&shown==null,"transient failure keeps the last confirmed availability");
      Invoke(window,"ApplyUpdate",new Dictionary<string,object>{{"state","current"},{"silent",true}});
      Check(dot.Visibility==Visibility.Collapsed&&shown==null,"verified up to date state clears the dot silently");
    }
    Invoke(window,"StartUpdateDotPreview",TimeSpan.FromMilliseconds(30));
    Invoke(window,"ApplyUpdate",new Dictionary<string,object>{{"state","current"},{"silent",true}});
    Check(dot.Visibility==Visibility.Visible&&!Field<bool>(window,"updateAvailable")&&shown==null,"preview shows the dot without claiming an update or showing a dialog");
    var previewDeadline=DateTime.UtcNow.AddSeconds(1);
    while(dot.Visibility==Visibility.Visible&&DateTime.UtcNow<previewDeadline){System.Threading.Thread.Sleep(5);PumpDispatcher();}
    Check(dot.Visibility==Visibility.Collapsed,"temporary preview must hide itself");
    typeof(OverlayWindow).GetField("quotaVisibility",PrivateInstance).SetValue(window,"weekly");
    Invoke(window,"SetMode","ultra");
    Invoke(window,"ApplyUpdate",silentUpdate);
    Check(surface.Height==20&&dot.Margin.Left==4.75&&dot.Margin.Top==8.25,"weekly-only ultra reserves space beside the bar without adding height");
    surface.Measure(new Size(surface.Width,surface.Height));surface.Arrange(new Rect(0,0,surface.Width,surface.Height));surface.UpdateLayout();
    var weeklyTrack=Field<Border[]>(window,"progressTracks")[1];
    var dotBounds=dot.TransformToAncestor(surface).TransformBounds(new Rect(new Point(0,0),dot.RenderSize));
    var trackBounds=weeklyTrack.TransformToAncestor(surface).TransformBounds(new Rect(new Point(0,0),weeklyTrack.RenderSize));
    Check(dotBounds.Left>=4&&trackBounds.Left-dotBounds.Right>=3,"the rendered dot has a clear gap from both the bar and the rim");
    Check(Math.Abs((dotBounds.Top+dotBounds.Height/2)-(trackBounds.Top+trackBounds.Height/2))<=1,"dot and bar align vertically");
    Invoke(window,"ApplyUpdate",new Dictionary<string,object>{{"state","current"},{"silent",true}});
    Check(dot.Visibility==Visibility.Collapsed&&weeklyTrack.Width==32,"the weekly bar returns to its normal width with no update");
    typeof(OverlayWindow).GetField("quotaVisibility",PrivateInstance).SetValue(window,"auto");
    Invoke(window,"SetMode","full");

    var installable=new Dictionary<string,object>(silentUpdate){{"canInstall",true}};
    installable["silent"]=false;
    Invoke(window,"ApplyUpdate",installable);
    Check(shown.WindowStyle==WindowStyle.None,"update window must not show a separate system caption");
    var heading=(DockPanel)((DockPanel)((Border)shown.Content).Child).Children[0];
    var titleClose=(Button)heading.Children[0];
    Check(titleClose.IsEnabled&&titleClose.Content.ToString()=="×"&&
      System.Windows.Automation.AutomationProperties.GetName(titleClose)=="Закрыть","custom header keeps an accessible close action");
    var installButtons=(StackPanel)UpdateBody(shown).Children[1];
    Check(installButtons.Children.Count==3&&((Button)installButtons.Children[0]).Content.ToString()=="Обновить","eligible stable package has a one click install action");
    CheckUpdateButtonContrast((Button)installButtons.Children[0]);
    ((Button)installButtons.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    var updateBody=UpdateBody(shown);
    var progress=updateBody.Children.OfType<ProgressBar>().SingleOrDefault();
    var waitingActions=updateBody.Children.OfType<StackPanel>().Single();
    Check(progress!=null&&progress.IsIndeterminate,"installing must show an honest progress indicator");
    Check(waitingActions.Children.Count==1&&opened==null,"installing removes actions that no longer apply");
    var hide=(Button)waitingActions.Children[0];
    Check(hide.IsEnabled&&hide.Content.ToString()=="Скрыть окно","users can hide the dialog while installation continues");
    CheckUpdateButtonContrast(hide);
    hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    var updateMenu=Field<MenuItem>(window,"updatesItem");
    Check(updateMenu.IsEnabled&&updateMenu.Header.ToString()=="Ход обновления…","the panel menu can reopen progress");
    Invoke(window,"ApplyUpdate",new Dictionary<string,object>{{"state","installing"}});
    Check(Field<Window>(window,"updateDialog")==null,"a delayed installer acknowledgement must not reopen a hidden dialog");
    MenuClick(updateMenu);
    Check(UpdateBody(shown).Children.OfType<ProgressBar>().Any(),"menu reopens progress without another check");
    Invoke(window,"ApplyUpdate",new Dictionary<string,object>{{"state","install-failed"},{"url",silentUpdate["url"]}});
    shown.Close();shown=null;
    var action=Field<MenuItem>(window,"updatesItem");MenuClick(action);Check(!action.IsEnabled,"update check must disable duplicate clicks");
    foreach(string language in new[]{"ru","en"})foreach(string theme in new[]{"dark","light"}) {
      Invoke(window,"SelectLanguage",language);Invoke(window,"SelectTheme",theme);
      var update=new Dictionary<string,object>{{"state","available"},{"currentVersion","1.1.0"},{"latestVersion","1.2.0"},{"url","https://github.com/MrBogomoll/chatgpt-limit-panel/releases/tag/v1.2.0"}};
      Invoke(window,"Apply",new Dictionary<string,object>{{"update",update}});Check(shown!=null&&action.IsEnabled,"manual result must show its own dialog and re-enable action");
      Check(!shown.ShowActivated,"delayed update result must not activate over the user's current app");
      var stack=UpdateBody(shown);var text=(TextBlock)stack.Children[0];Check(text.Text.Contains("1.2.0")&&text.Text.Contains("1.1.0"),"result must show available and installed versions");
      Check(text.Text.Contains(language=="en"?"available":"Доступна"),"result must use selected language");
      var buttons=(StackPanel)stack.Children[1];Check(buttons.Children.Count==2,"available update needs explicit release and close buttons");
      Check(buttons.Children.OfType<Button>().All(button=>button.IsEnabled&&ColorOf(button.Foreground)==ParseColor(theme=="dark"?ThemePalette.Dark.MenuText:ThemePalette.Light.MenuText)),"actions stay readable in both panel themes");
      foreach(var button in buttons.Children.OfType<Button>())CheckUpdateButtonContrast(button);
      Check(opened==null,"checking must not open a browser automatically");((Button)buttons.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Check(opened==Convert.ToString(update["url"]),"only explicit click opens verified release");opened=null;
      ((Button)buttons.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));shown=null;
    }
    foreach(string state in new[]{"current","ahead","error"}) {
      Invoke(window,"Apply",new Dictionary<string,object>{{"update",new Dictionary<string,object>{{"state",state},{"reason","network"},{"currentVersion","1.1.0"},{"latestVersion","1.0.1"}}}});
      var stack=UpdateBody(shown);Check(((StackPanel)stack.Children[1]).Children.Count==1,"non-update results must not offer a download");shown.Close();shown=null;
    }
    Invoke(window,"Apply",new Dictionary<string,object>{{"update",new Dictionary<string,object>{{"state","available"},{"url","file:///C:/bad.exe"},{"latestVersion","1.2.0"},{"currentVersion","1.1.0"}}}});
    Check(((StackPanel)UpdateBody(shown).Children[1]).Children.Count==1,"untrusted release URL must have no open action");shown.Close();
    Check(Field<TextBlock[]>(window,"values")[0].Text=="100%","update messages must not replace quota rows");
    IntPtr foreground=Native.GetForegroundWindow();
    typeof(OverlayWindow).GetField("showUpdateDialog",PrivateInstance).SetValue(window,new Action<Window>(delegate(Window dialog){shown=dialog;dialog.WindowStartupLocation=WindowStartupLocation.Manual;dialog.Left=-32000;dialog.Top=-32000;showProduction(dialog);}));
    Invoke(window,"Apply",new Dictionary<string,object>{{"update",new Dictionary<string,object>{{"state","current"},{"currentVersion","1.1.0"}}}});PumpDispatcher();
    Check(shown.IsVisible&&Native.GetForegroundWindow()==foreground,"production result Show must preserve foreground focus");shown.Close();
    Console.WriteLine("PASS native updates: manual request, separate explicit release opening, RU/EN dark/light and isolated quota state");
  }
  static void TaskbarSettingsTest(ref OverlayWindow window,string directory) {
    Known(window);
    Check(!Field<bool>(window,"taskbarEnabled"),"taskbar display must default off");
    var toggle=Field<MenuItem>(window,"taskbarEnabledItem");
    Check(Convert.ToString(toggle.Header).Contains("Показывать"),"Russian taskbar toggle must be discoverable");
    MenuClick(toggle);Check(Field<bool>(window,"taskbarEnabled"),"taskbar toggle must enable independent view");
    var settings=(MenuItem)toggle.Parent;Check(settings.Items.Count==3&&((MenuItem)settings.Items[1]).Tag.ToString()=="taskbarContent"&&((MenuItem)settings.Items[2]).Tag.ToString()=="taskbarResetPosition","taskbar menu exposes visibility, content selection and reset without redundant side or status entries");
    Invoke(window,"SetTaskbarPosition",.23);Check(Field<double?>(window,"taskbarPosition")==.23,"manual drag position is retained until explicit reset");
    MenuClick(Field<MenuItem>(window,"taskbarResetPositionItem"));
    Check(Field<string>(window,"taskbarSide")=="right"&&!Field<double?>(window,"taskbarPosition").HasValue,"reset clears the dragged position and restores default placement without disabling the indicator");
    Invoke(window,"SelectMode","ultra");Invoke(window,"SelectTheme","light");Invoke(window,"SelectLanguage","en");
    Check(Convert.ToString(toggle.Header).Contains("Show"),"English toggle must translate live");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));Known(window);
    Check(Field<bool>(window,"taskbarEnabled")&&Field<string>(window,"taskbarSide")=="right","taskbar settings must survive reconstruction");
    Check(Field<string>(window,"language")=="en"&&Field<string>(window,"themeMode")=="light"&&Field<string>(window,"preferredMode")=="ultra","taskbar settings must preserve language/theme/view");
    Invoke(window,"SetTaskbarSide","left");MenuClick(Field<MenuItem>(window,"taskbarEnabledItem"));
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));Known(window);
    Check(!Field<bool>(window,"taskbarEnabled")&&Field<string>(window,"taskbarSide")=="left","off must persist and retain chosen side");
    Console.WriteLine("PASS native taskbar-settings: visibility, explicit position reset, legacy placement, RU/EN and preserved settings");
  }
  static Border TaskbarSurface(OverlayWindow window) {
    var taskbar=Field<TaskbarWindow>(window,"taskbarWindow");
    Check(taskbar!=null,"enabled taskbar fixture must create its own percentage view");
    return (Border)typeof(TaskbarWindow).GetField("surface",PrivateInstance).GetValue(taskbar);
  }
  static void TaskbarRecreationTest(OverlayWindow window,string directory) {
    var sample=new TaskbarSnapshot{Handle=new IntPtr(123),Bounds=new TaskbarArea{X=-32000,Y=-32000,Width=1920,Height=48},Scale=1,Visible=true,OccupancyKnown=true};
    typeof(OverlayWindow).GetField("taskbarSnapshotReader",PrivateInstance).SetValue(window,new Func<TaskbarSnapshot>(delegate{return sample;}));
    typeof(OverlayWindow).GetField("targetMatcher",PrivateInstance).SetValue(window,new Func<IntPtr,bool>(delegate{return false;}));
    Apply(window,Row("5 ч","73%","31.12","23:59","","normal"),Row("Нед.","29%","31.12","00:00","устар.","warning"));Invoke(window,"SelectLanguage","en");Invoke(window,"SelectTheme","light");Invoke(window,"SelectMode","ultra");
    MenuClick(Field<MenuItem>(window,"taskbarResetPositionItem"));MenuClick(Field<MenuItem>(window,"taskbarEnabledItem"));Invoke(window,"SetBackgroundTransparency",100);
    var mainHandle=new WindowInteropHelper(window).EnsureHandle();IntPtr foreground=Native.GetForegroundWindow();
    typeof(OverlayWindow).GetField("appSignalSent",PrivateInstance).SetValue(window,true);
    typeof(OverlayWindow).GetField("lastAppReady",PrivateInstance).SetValue(window,false);
    string preferencesPath=Path.Combine(directory,"settings.json"),before=File.ReadAllText(preferencesPath);DateTime modified=File.GetLastWriteTimeUtc(preferencesPath);
    var commands=new StringWriter(CultureInfo.InvariantCulture);TextWriter output=Console.Out;Console.SetOut(commands);
    try {
      for(int cycle=0;cycle<3;cycle++) {
        var previous=Field<TaskbarWindow>(window,"taskbarWindow");var previousMenu=Field<ContextMenu>(window,"taskbarMenu");var previousWatcher=Field<MenuDismissWatcher>(window,"taskbarMenuDismiss");
        Check(previous!=null&&previous.IsVisible,"recreation fixture begins with a visible own offscreen percentage window");
        previousMenu.Visibility=Visibility.Collapsed;previousMenu.IsOpen=true;PumpDispatcher();
        previousMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));Check(previousWatcher.Hook!=IntPtr.Zero,"old menu owns its own dismissal observer before recreation");
        if(cycle==1)Check(DestroyWindow(new WindowInteropHelper(previous).Handle),"only the own fixture native HWND is destroyed");else previous.Close();
        if(cycle==0) {
          typeof(OverlayWindow).GetField("motionDeadline",PrivateInstance).SetValue(window,(long)(System.Diagnostics.Stopwatch.GetTimestamp()*1000.0/System.Diagnostics.Stopwatch.Frequency)+5000);
          var movement=Field<DispatcherTimer>(window,"motionTracker");movement.Start();
          Invoke(window,"UpdatePlacement");Invoke(window,"SyncTaskbar");
          Check(Object.ReferenceEquals(previous,Field<TaskbarWindow>(window,"taskbarWindow")),"frame-rate movement defers taskbar reconstruction until ordinary tracking resumes");movement.Stop();
        }
        Invoke(window,"UpdatePlacement");PumpDispatcher();
        var replacement=Field<TaskbarWindow>(window,"taskbarWindow");var replacementMenu=Field<ContextMenu>(window,"taskbarMenu");var replacementWatcher=Field<MenuDismissWatcher>(window,"taskbarMenuDismiss");
        Check(replacement!=null&&!Object.ReferenceEquals(previous,replacement)&&replacement.IsVisible,"the ordinary placement tick must replace a permanently closed or destroyed percentage window");
        Check(!Object.ReferenceEquals(previousMenu,replacementMenu)&&!Object.ReferenceEquals(previousWatcher,replacementWatcher),"the recreated percentage window receives a new menu and observer");
        Check(!previousMenu.IsOpen&&previousWatcher.Hook==IntPtr.Zero,"old popup and native observer are released before replacement");
        previousWatcher.Start();Check(previousWatcher.Hook==IntPtr.Zero,"the retired observer is disposed and cannot restart");
        Check(replacement.Background is SolidColorBrush&&ColorOf(replacement.Background).A>0,"a completely clear recreated panel preserves a native input surface");
        Check(ColorOf(TaskbarSurface(window).Background).A==0,"the recreated percentage background retains full saved transparency");
        foreach(string name in new[]{"upper","lower"}) {
          var label=(TextBlock)typeof(TaskbarWindow).GetField(name,PrivateInstance).GetValue(replacement);
          Check(label.Text==(name=="upper"?"73%":"29%")&&ColorOf(label.Foreground).A==255,"current ordered quota text remains opaque and survives recreation");
          Check(ColorOf(label.Foreground)==ParseColor(ThemePalette.Light.Tone(name=="upper"?"normal":"warning"))&&label.Opacity<1,"current light-theme quota tones and stale state survive recreation");
        }
        Check(Field<Slider>(window,"transparencySlider").Value==100&&Convert.ToString(((MenuItem)replacementMenu.Items[0]).Header).Contains("Show"),"recreated controls preserve transparency and selected English language");
        replacementMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));IntPtr newHook=replacementWatcher.Hook;Check(newHook!=IntPtr.Zero,"new menu registers a fresh observer");
        previousMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));Check(replacementWatcher.Hook==newHook,"a late close notification from the retired menu cannot stop the replacement observer");
        replacementMenu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));Check(replacementWatcher.Hook==IntPtr.Zero,"replacement menu still releases its own observer normally");
        Check(Native.IsWindow(mainHandle)&&!Field<bool>(window,"closing")&&!window.IsVisible,"replacing only the percentage child leaves the main GUI process and hidden main HWND intact");
        Check(Field<string>(window,"language")=="en"&&Field<string>(window,"themeMode")=="light"&&Field<string>(window,"preferredMode")=="ultra"&&Field<string>(window,"taskbarSide")=="right","all unrelated presentation settings survive recreation");
      }
      var active=Field<TaskbarWindow>(window,"taskbarWindow");
      typeof(OverlayWindow).GetField("paused",PrivateInstance).SetValue(window,true);Invoke(window,"SyncTaskbar");active.Close();Invoke(window,"UpdatePlacement");
      var paused=Field<TaskbarWindow>(window,"taskbarWindow");Check(paused!=null&&!Object.ReferenceEquals(active,paused)&&!paused.Enabled&&!paused.IsVisible&&Field<bool>(window,"paused"),"recreation while paused must not enable, display or resume the percentage view");
      typeof(OverlayWindow).GetField("taskbarEnabled",PrivateInstance).SetValue(window,false);Invoke(window,"SyncMenu");paused.Close();Invoke(window,"UpdatePlacement");
      Check(Field<TaskbarWindow>(window,"taskbarWindow")==null&&Field<ContextMenu>(window,"taskbarMenu")==null&&Field<MenuDismissWatcher>(window,"taskbarMenuDismiss")==null,"disabled percentage mode disposes a destroyed instance without creating a replacement");
      Check(File.ReadAllText(preferencesPath)==before&&File.GetLastWriteTimeUtc(preferencesPath)==modified,"recreation must not rewrite saved preferences");
      Check(commands.ToString().Length==0,"recreation must not emit backend, pause, resume or lifecycle commands");
      Check(Native.GetForegroundWindow()==foreground,"every recovery phase preserves the user's actual foreground window");
    }finally{Console.SetOut(output);}
    typeof(OverlayWindow).GetField("paused",PrivateInstance).SetValue(window,false);
    MenuClick(Field<MenuItem>(window,"taskbarEnabledItem"));var slider=Field<Slider>(window,"transparencySlider");slider.Value=35;
    Check(Field<bool>(window,"taskbarEnabled")&&Field<int>(window,"backgroundTransparency")==35,"percentage controls remain functional after disable, reenable and recreation");
    Console.WriteLine("PASS native taskbar-recreation: closed/native-destroyed child recovery, retired menus, preserved rows/preferences/pause/focus and current inputs");
  }
  static void AssertBackgroundAlpha(OverlayWindow window,byte alpha) {
    Check(ColorOf(Field<Border>(window,"panel").Background).A==(byte)Math.Round(Field<int>(window,"sidebarBackgroundOpacity")*255.0/100),"sidebar opacity must be independent of taskbar transparency");
    Check(ColorOf(TaskbarSurface(window).Background).A==alpha,"taskbar percentages must apply the same selected background transparency");
    Check(window.Opacity==1&&Field<TaskbarWindow>(window,"taskbarWindow").Opacity==1,"background adjustment must not fade either window as a whole");
    foreach(var label in Field<TextBlock[]>(window,"values"))Check(ColorOf(label.Foreground).A==255,"quota text must remain opaque at every transparency setting");
    foreach(string name in new[]{"upper","lower"}) {
      var label=(TextBlock)typeof(TaskbarWindow).GetField(name,PrivateInstance).GetValue(Field<TaskbarWindow>(window,"taskbarWindow"));
      Check(ColorOf(label.Foreground).A==255,"taskbar percentage foreground must remain opaque");
    }
    Check(ColorOf(Field<Border>(window,"panel").BorderBrush).A==255,"the frame must remain opaque");
    foreach(var fill in Field<Border[]>(window,"progressFills"))Check(ColorOf(fill.Background).A==255,"progress indicators must retain opaque brushes");
    Check(ColorOf(Field<ContextMenu>(window,"taskbarMenu").Background).A==255,"the slider menu background must retain its normal opacity");
  }
  static void TransparencyTest(ref OverlayWindow window,string directory) {
    string settings=Path.Combine(directory,"settings.json"),state=Path.Combine(directory,"state.json");
    window.Close();File.WriteAllText(settings,"{\"other\":\"keep\",\"language\":\"en\",\"themeMode\":\"dark\",\"displayMode\":\"ultra\",\"autoStartEnabled\":false}");
    window=NewWindow(state);
    Apply(window,Row("5 ч","75%","31.12","23:59","","normal"),Row("Нед.","40%","31.12","00:00","","normal"));
    Check(Field<int>(window,"backgroundTransparency")==50,"missing transparency must default to fifty percent");
    Invoke(window,"SetTaskbarEnabled",true);
    var slider=Field<Slider>(window,"transparencySlider");
    Check(slider!=null&&slider.Minimum==0&&slider.Maximum==100&&slider.Value==50,"taskbar menu must expose the complete percentage range and current selection");
    Check(slider.IsSnapToTickEnabled&&slider.TickFrequency==1&&!slider.Focusable,"slider must allow whole percentages without taking keyboard focus");
    var menu=Field<ContextMenu>(window,"taskbarMenu");bool staysOpen=false;
    foreach(object item in menu.Items) {
      var host=item as MenuItem;if(host==null)continue;
      var content=host.Header as Panel;
      if(content!=null&&content.Children.Contains(slider))staysOpen=host.StaysOpenOnClick;
    }
    Check(staysOpen,"the slider host must keep its menu open while adjusting the value");
    AssertBackgroundAlpha(window,128);
    slider.Value=75;PumpDispatcher();
    Check(Field<int>(window,"backgroundTransparency")==75&&Field<TextBlock>(window,"transparencyLabel").Text.Contains("75%"),"a real slider change must update the selected percentage and visible label");
    AssertBackgroundAlpha(window,64);
    var saved=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(settings)) as Dictionary<string,object>;
    Check(Convert.ToInt32(saved["backgroundTransparency"])==75&&Convert.ToString(saved["other"])=="keep"&&!(bool)saved["autoStartEnabled"],"slider changes must persist immediately while preserving unrelated and autostart choices");
    Invoke(window,"SelectTheme","light");
    Color light=ColorOf(Field<Border>(window,"panel").Background);
    Check(light.R==243&&light.G==243&&light.B==244&&Field<int>(window,"backgroundTransparency")==75,"manual theme changes must preserve the percentage while updating surface RGB");
    AssertBackgroundAlpha(window,64);
    Invoke(window,"SetTaskbarEnabled",false);Invoke(window,"SetBackgroundTransparency",35);
    window.Close();window=NewWindow(state);
    Apply(window,Row("5 ч","75%","31.12","23:59","","normal"),Row("Нед.","40%","31.12","00:00","","normal"));
    Check(!Field<bool>(window,"taskbarEnabled")&&Field<int>(window,"backgroundTransparency")==35,"a disabled taskbar view and transparency must survive reconstruction");
    Check(Field<string>(window,"language")=="en"&&Field<string>(window,"themeMode")=="light"&&Field<string>(window,"preferredMode")=="ultra"&&!Field<bool>(window,"autoStartEnabled"),"transparency changes must preserve language, theme, mode and disabled autostart");
    Invoke(window,"SetTaskbarEnabled",true);slider=Field<Slider>(window,"transparencySlider");
    Check(slider.Value==35,"reopening the taskbar view must restore the saved slider value");AssertBackgroundAlpha(window,166);
    slider.Value=0;PumpDispatcher();AssertBackgroundAlpha(window,255);
    slider.Value=100;PumpDispatcher();AssertBackgroundAlpha(window,0);
    Invoke(window,"SetBackgroundTransparency",-25);Check(slider.Value==0&&Field<int>(window,"backgroundTransparency")==0,"negative programmatic transparency must clamp to zero");AssertBackgroundAlpha(window,255);
    Invoke(window,"SetBackgroundTransparency",125);Check(slider.Value==100&&Field<int>(window,"backgroundTransparency")==100,"oversized programmatic transparency must clamp to one hundred");AssertBackgroundAlpha(window,0);
    foreach(string fixture in new[]{"{}","{\"backgroundTransparency\":null}","{\"backgroundTransparency\":true}","{\"backgroundTransparency\":\"75\"}","{\"backgroundTransparency\":75.5}","{\"backgroundTransparency\":-1}","{\"backgroundTransparency\":101}","[]","null","{invalid"}) {
      window.Close();File.WriteAllText(settings,fixture);window=NewWindow(state);Known(window);
      Check(Field<int>(window,"backgroundTransparency")==50&&ColorOf(Field<Border>(window,"panel").Background).A==128,"malformed or out-of-range saved transparency must safely default to fifty percent");
    }
    foreach(int percentage in new[]{0,100}) {
      window.Close();File.WriteAllText(settings,"{\"backgroundTransparency\":"+percentage+"}");window=NewWindow(state);Known(window);
      Check(Field<int>(window,"backgroundTransparency")==percentage,"valid endpoint preferences must survive reconstruction");
    }
    Console.WriteLine("PASS native transparency: live slider, both backgrounds, opaque content, persistence, themes and validated range");
  }
  static void SidebarOpacityTest(ref OverlayWindow window,string directory) {
    Known(window);var slider=Field<Slider>(window,"sidebarOpacitySlider");
    Check(slider.Minimum==0&&slider.Maximum==100&&slider.Template!=null,"sidebar must expose the modern full-range slider");
    int taskbarTransparency=Field<int>(window,"backgroundTransparency");
    foreach(int value in new[]{100,0,35,100}) {
      slider.Value=value;
      Check(Field<int>(window,"sidebarBackgroundOpacity")==value,"live slider must apply opacity");
      Check(ColorOf(Field<Border>(window,"panel").Background).A==(byte)Math.Round(value*255.0/100),"100% must be fully opaque and zero fully clear");
      Check(Field<int>(window,"backgroundTransparency")==taskbarTransparency,"sidebar control must not affect taskbar");
      foreach(var text in Field<TextBlock[]>(window,"values"))Check(ColorOf(text.Foreground).A==255,"text must remain opaque");
      Check(window.Opacity==1&&ColorOf(Field<Border>(window,"panel").BorderBrush).A==255,"frame and entire window must not fade");
    }
    Invoke(window,"SelectHeaderPlacement","free");Invoke(window,"SelectTheme","light");
    Check(ColorOf(Field<Border>(window,"panel").Background).A==255,"floating light panel must keep its opaque background");
    Invoke(window,"SetBackgroundTransparency",90);Check(Field<int>(window,"sidebarBackgroundOpacity")==100,"taskbar slider must not change sidebar");
    Invoke(window,"SelectLanguage","en");Check(Field<TextBlock>(window,"sidebarOpacityLabel").Text=="Background opacity: 100%","label must follow language");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));Known(window);
    Check(Field<int>(window,"sidebarBackgroundOpacity")==100&&Field<int>(window,"backgroundTransparency")==90&&!Field<bool>(window,"sidebarPinned"),"both values and free mode must persist independently");
    Invoke(window,"SetSidebarOpacity",-2);Check(Field<int>(window,"sidebarBackgroundOpacity")==0,"opacity clamps negative values");
    Invoke(window,"SetSidebarOpacity",102);Check(Field<int>(window,"sidebarBackgroundOpacity")==100,"opacity clamps large values");
    Console.WriteLine("PASS native sidebar-opacity: live independent slider, opaque text/frame, theme/language and persisted free mode");
  }
  static void MenuPlacementTest(OverlayWindow window) {
    var menu=Field<ContextMenu>(window,"optionsMenu");
    Check(menu.Placement==System.Windows.Controls.Primitives.PlacementMode.Right && Object.ReferenceEquals(menu.PlacementTarget,Field<Border>(window,"panel")),"context menu must anchor beside the entire panel, not at the click point");
    Check(menu.HorizontalOffset>=6,"context menu must leave a visible gap from the panel");
    Known(window);Console.WriteLine("PASS native menu-placement: side anchoring and gap prevent click-point overlap");
  }
  static void MenuLayerTest(OverlayWindow window) {
    var apply=typeof(OverlayWindow).GetMethod("ApplyAttachedPlacement",BindingFlags.Static|BindingFlags.NonPublic);
    Check(apply!=null,"native placement must expose the production move operation for an own-window integration test");
    IntPtr overlay=IntPtr.Zero,menu=IntPtr.Zero;
    try {
      // Only our two synthetic HWNDs, offscreen and WS_EX_NOACTIVATE. No external
      // application is clicked, moved, activated or captured by this check.
      overlay=CreateWindowEx(0x08000088,"STATIC","Quota own overlay test",0x80000000,-32000,-32000,46,192,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
      menu=CreateWindowEx(0x08000088,"STATIC","Quota own menu test",0x80000000,-31980,-32000,240,240,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
      Check(overlay!=IntPtr.Zero && menu!=IntPtr.Zero,"own test HWND creation must succeed");
      Native.SetWindowPos(overlay,new IntPtr(-1),-32000,-32000,46,192,0x10|0x40);
      Native.SetWindowPos(menu,new IntPtr(-1),-31980,-32000,240,240,0x10|0x40);
      Check(IsAbove(menu,overlay),"test menu must initially be above the panel");
      var placement=new Placement {X=-32000,Y=-32000,Width=46,Height=192};
      for(int tick=0;tick<4;tick++)apply.Invoke(null,new object[]{overlay,menu,placement,true});
      Check(IsAbove(menu,overlay),"tracker ticks must not raise the panel over its open menu");
      apply.Invoke(null,new object[]{overlay,menu,placement,false});
      Check(IsAbove(overlay,menu),"normal closed-menu placement must retain topmost following behavior");
    }finally {if(menu!=IntPtr.Zero)DestroyWindow(menu);if(overlay!=IntPtr.Zero)DestroyWindow(overlay);}
    Known(window);Console.WriteLine("PASS native menu-layer: actual offscreen HWND ordering survives tracker updates");
  }
  static void MenuDismissTest(OverlayWindow window) {
    var type=typeof(OverlayWindow).Assembly.GetType("QuotaOverlay.MenuDismissWatcher");
    Check(type!=null,"menu must observe outside clicks independently of WPF focus/capture");
    bool open=true;int dismissed=0,lookups=0;uint own=(uint)System.Diagnostics.Process.GetCurrentProcess().Id;
    Func<Native.Point,uint> lookup=delegate(Native.Point point){lookups++;return point.X==Int32.MinValue+101?own+1:own;};
    var watcher=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{Dispatcher.CurrentDispatcher,new Func<bool>(delegate{return open;}),new Action(delegate{open=false;dismissed++;}),lookup},null);
    var start=type.GetMethod("Start");var stop=type.GetMethod("Stop");var observe=type.GetMethod("Observe",BindingFlags.Instance|BindingFlags.NonPublic);var hook=type.GetProperty("Hook");
    IntPtr data=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Native.Point)));
    try {
      start.Invoke(watcher,null);IntPtr installed=(IntPtr)hook.GetValue(watcher,null);Check(installed!=IntPtr.Zero,"menu-open watcher must register its native observer");
      start.Invoke(watcher,null);Check((IntPtr)hook.GetValue(watcher,null)==installed,"repeated menu open must not install duplicate observers");
      Marshal.StructureToPtr(new Native.Point {X=Int32.MinValue+100,Y=Int32.MinValue+200},data,false);
      observe.Invoke(watcher,new object[]{0,new IntPtr(0x201),data});PumpDispatcher();
      Check(open && dismissed==0,"clicking the badge or an own popup/submenu must keep menu navigation intact");
      Marshal.StructureToPtr(new Native.Point {X=Int32.MinValue+101,Y=Int32.MinValue+200},data,false);
      observe.Invoke(watcher,new object[]{0,new IntPtr(0x201),data});PumpDispatcher();
      Check(!open && dismissed==1,"button-down over another process, including its blank sidebar, must dismiss once");
      open=true;int before=lookups;
      observe.Invoke(watcher,new object[]{-1,new IntPtr(0x201),IntPtr.Zero});
      observe.Invoke(watcher,new object[]{0,new IntPtr(0x200),IntPtr.Zero});PumpDispatcher();
      Check(open && lookups==before,"mouse movement and negative hook codes must not inspect or dismiss anything");
      observe.Invoke(watcher,new object[]{0,new IntPtr(0x204),data});stop.Invoke(watcher,null);start.Invoke(watcher,null);PumpDispatcher();
      Check(open && dismissed==1,"a queued old click must not dismiss a reopened menu session");
      stop.Invoke(watcher,null);Check((IntPtr)hook.GetValue(watcher,null)==IntPtr.Zero,"closed menus must release their native observer");
      var menu=Field<ContextMenu>(window,"optionsMenu");var bound=Field<object>(window,"menuDismiss");
      menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
      Check((IntPtr)hook.GetValue(bound,null)!=IntPtr.Zero,"production menu Opened must attach its observer");
      menu.RaiseEvent(new RoutedEventArgs(ContextMenu.ClosedEvent));
      Check((IntPtr)hook.GetValue(bound,null)==IntPtr.Zero,"production menu Closed must detach its observer");
    }finally{stop.Invoke(watcher,null);Marshal.FreeHGlobal(data);}
    Console.WriteLine("PASS native menu-dismiss: outside-click dispatch, own submenus, generation guard and native observer lifecycle");
  }
  static void CombinedZeroTest(ref OverlayWindow window,string directory) {
    Invoke(window,"SetCompact",false);MenuClick(Field<MenuItem>(window,"fullBothItem"));
    Apply(window,Row("5 ч","0%","25.10","06:13","","critical"),Row("Нед.","25%","31.10","20:10","","warning"));
    var outline=Field<System.Windows.Shapes.Path>(window,"progressOutline");
    var tracks=Field<Border[]>(window,"progressTracks");var fills=Field<Border[]>(window,"progressFills");
    Check(tracks[0].Visibility==Visibility.Visible && tracks[1].Visibility==Visibility.Visible && outline.Visibility==Visibility.Visible,"combined mode must display bars and outline simultaneously");
    Check(fills[0].Width==32 && ColorOf(fills[0].Background)==ParseColor("#E6A0A1"),"known zero quota must render a full red warning bar");
    Check(Math.Abs(fills[1].Width-8)<.01,"nonzero quota must retain its actual fraction");
    Check(ColorOf(outline.Stroke)==ParseColor("#E6A0A1") && Math.Abs(outline.Data.Bounds.Bottom-(Layout.PanelHeight-1.25))<.1,"known zero selected quota must render a full red frame");
    Check(Field<TextBlock[]>(window,"values")[0].Text=="0%","warning graphics must never change the numeric zero value");
    MenuClick(Field<MenuItem>(window,"weeklyProgressItem"));
    Check(ColorOf(outline.Stroke)==ParseColor("#E3B382"),"combined source selection must still follow weekly quota");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));AssertUnshown(window);
    Check(Field<string>(window,"fullProgressMode")=="both" && Field<string>(window,"contourWindow")=="weekly","combined mode and source must persist");
    MenuClick(Field<MenuItem>(window,"shortProgressItem"));
    Invoke(window,"SetCompact",true);
    Apply(window,Row("5 ч","0%","25.10","06:13","","critical"),Row("Нед.","25%","31.10","20:10","","warning"));
    outline=Field<System.Windows.Shapes.Path>(window,"progressOutline");
    Check(ColorOf(outline.Stroke)==ParseColor("#E6A0A1") && Math.Abs(outline.Data.Bounds.Bottom-(Layout.CompactHeight-1.25))<.1,"compact zero must also show a complete red warning frame");
    Apply(window,Row("5 ч","—","—","—","","unknown"),Row("Нед.","—","—","—","","unknown"));
    Check(outline.Data.IsEmpty() && Field<Border[]>(window,"progressFills")[0].Width==0,"unknown quota must not produce the exhausted warning");
    MenuClick(Field<MenuItem>(window,"fullOffItem"));
    Apply(window,Row("5 ч","0%","25.10","06:13","","critical"),Row("Нед.","0%","31.10","20:10","","critical"));
    Check(outline.Visibility==Visibility.Collapsed,"zero must respect an explicitly disabled contour");
    Console.WriteLine("PASS native combined-zero: simultaneous indicators and full red exhausted warning distinct from off and unknown");
  }
  static void ResizeAspectTest(OverlayWindow window) {
    Known(window);
    var root=(FrameworkElement)window.Content;var surface=Field<Grid>(window,"surface");
    foreach(double scale in new[]{1.0,1.25,1.5,2.0})foreach(bool compactMode in new[]{false,true,false,true}) {
      Invoke(window,"SetCompact",compactMode);
      // Simulate the frame where HWND/viewport still has the previous mode's height.
      double oldHeight=Layout.HeightForMode(compactMode?"full":"compact",false,false,Field<int>(window,"staleRowCount"))*scale;
      root.Measure(new Size(46*scale,oldHeight));root.Arrange(new Rect(0,0,46*scale,oldHeight));root.UpdateLayout();
      Rect rendered=surface.TransformToAncestor(root).TransformBounds(new Rect(new Point(0,0),surface.RenderSize));
      double expectedHeight=Field<Border>(window,"panel").Height*scale;
      Check(Math.Abs(rendered.Width-46*scale)<.1 && Math.Abs(rendered.Height-expectedHeight)<.1,
        "intermediate viewport must not stretch or shrink the badge; actual "+rendered+" expected height "+expectedHeight);
      Check(Math.Abs(rendered.Bottom-oldHeight)<.1,"badge must keep its bottom anchor during intermediate layout");
    }
    Console.WriteLine("PASS native resize-aspect: both directions and four DPI scales preserve glyph/frame proportions in mismatched viewports");
  }
  static void ResizeNativeTest(OverlayWindow window) {
    var handle=new WindowInteropHelper(window).EnsureHandle();AssertUnshown(window,true);
    Field<DispatcherTimer>(window,"tracker").Stop();
    var hook=Field<IntPtr>(window,"eventHook");if(hook!=IntPtr.Zero){Native.UnhookWinEvent(hook);typeof(OverlayWindow).GetField("eventHook",PrivateInstance).SetValue(window,IntPtr.Zero);}
    Native.Rect before,after;Native.GetClientRect(handle,out before);
    Invoke(window,"SetCompact",false);Native.GetClientRect(handle,out after);
    Check(before.Bottom-before.Top==after.Bottom-after.Top,"content change must not separately resize a live HWND before the atomic placement");
    Console.WriteLine("PASS native resize-native: content change waits for one authoritative native size/position update");
  }
  static void UltraTest(OverlayWindow window) {
    MenuClick(Field<MenuItem>(window,"fullBothItem"));
    Invoke(window,"SelectMode","ultra");
    Apply(window,Row("5 ч","25%","25.10","14:59","","warning"),Row("Нед.","0%","01.11","09:59","","critical"));
    var panel=Field<Border>(window,"panel");
    Check(panel.Height==Layout.UltraHeight,"ultra must use a 32 DIP frame");
    foreach(string group in new[]{"values","dates","times","periods","markers"})foreach(var text in Field<TextBlock[]>(window,group))Check(text.Visibility==Visibility.Collapsed,"ultra must have no quota/reset text");
    Check(Field<TextBlock>(window,"staleLabel").Visibility==Visibility.Collapsed && Field<Border>(window,"divider").Visibility==Visibility.Collapsed,"ultra must contain only two bars inside its frame");
    panel.Measure(new Size(46,32));panel.Arrange(new Rect(0,0,46,32));panel.UpdateLayout();
    var tracks=Field<Border[]>(window,"progressTracks");var fills=Field<Border[]>(window,"progressFills");
    Rect upper=tracks[0].TransformToAncestor(panel).TransformBounds(new Rect(new Point(),tracks[0].RenderSize));
    Rect lower=tracks[1].TransformToAncestor(panel).TransformBounds(new Rect(new Point(),tracks[1].RenderSize));
    Check(tracks[0].Visibility==Visibility.Visible && tracks[1].Visibility==Visibility.Visible && upper.Top>0 && upper.Bottom<lower.Top && lower.Bottom<32,"both separated ultra bars must fit in the frame");
    Check(fills[0].Width==8 && fills[1].Width==32 && ColorOf(fills[1].Background)==ParseColor("#E6A0A1"),"ultra bars must show each quota, including full red known-zero warning");
    var outline=Field<System.Windows.Shapes.Path>(window,"progressOutline");
    Check(outline.Visibility==Visibility.Visible && outline.Height==Layout.UltraHeight && ColorOf(outline.Stroke)==ParseColor("#E3B382"),"ultra default contour must represent short quota");
    MenuClick(Field<MenuItem>(window,"weeklyProgressItem"));
    Check(ColorOf(outline.Stroke)==ParseColor("#E6A0A1") && Math.Abs(outline.Data.Bounds.Bottom-(Layout.UltraHeight-1.25))<.1,"ultra weekly zero must draw a complete red frame");
    Apply(window,Row("5 ч","—","—","—","","unknown"),Row("Нед.","—","—","—","","unknown"));
    Check(fills[0].Width==0 && fills[1].Width==0 && outline.Data.IsEmpty(),"ultra unknown must not fabricate remaining quota");
    Apply(window,Row("5 ч","50%","25.10","14:59","устар.","normal"),Row("Нед.","75%","01.11","09:59","устар.","normal"));
    Check(tracks[0].Opacity<1 && outline.Opacity<1 && Field<TextBlock>(window,"staleLabel").Visibility==Visibility.Collapsed,"ultra stale values must dim without adding text");
    MenuClick(Field<MenuItem>(window,"fullOffItem"));
    Check(outline.Visibility==Visibility.Collapsed && tracks[0].Visibility==Visibility.Visible,"ultra contour switch must preserve both bars");
    Console.WriteLine("PASS native ultra: two stacked bars, no text, selected frame, zero, unknown and stale states");
  }
  static void SharedIndicatorTest(OverlayWindow window) {
    var menu=Field<ContextMenu>(window,"optionsMenu");MenuItem shared=null;
    foreach(object entry in ((MenuItem)((MenuItem)Field<MenuItem>(window,"fullProgressItem").Parent).Parent).Items) {
      var item=entry as MenuItem;if(item==null)continue;
      string header=Convert.ToString(item.Header);
      Check(header!="Контур в компактном виде" && header!="Ультракомпактный вид","separate contour settings must be removed");
      if(header=="Индикатор")shared=item;
    }
    Check(shared!=null && shared.Items.Count==4,"one visible indicator menu must contain the four exclusive choices");
    Known(window);
    foreach(string choice in new[]{"bars","outline","both","off"}) {
      MenuClick(Field<MenuItem>(window,choice=="bars"?"fullProgressItem":choice=="outline"?"fullOutlineItem":choice=="both"?"fullBothItem":"fullOffItem"));
      foreach(string mode in new[]{"full","compact","ultra"}) {
        Invoke(window,"SetMode",mode);
        bool bars=mode=="ultra"||choice=="bars"||choice=="both",outline=choice=="outline"||choice=="both";
        var tracks=Field<Border[]>(window,"progressTracks");
        Check((tracks[0].Visibility==Visibility.Visible)==bars && (tracks[1].Visibility==Visibility.Visible)==bars,"shared bar choice must apply to "+mode+"/"+choice);
        Check((Field<System.Windows.Shapes.Path>(window,"progressOutline").Visibility==Visibility.Visible)==outline,"shared outline choice must apply to "+mode+"/"+choice);
        if(mode=="compact") {
          AssertCompactFits(window);
          var panel=Field<Border>(window,"panel");
          var resets=new[]{Field<TextBlock[]>(window,"times")[0],Field<TextBlock[]>(window,"dates")[1]};
          if(bars)for(int i=0;i<2;i++) {
            Rect bounds=tracks[i].TransformToAncestor(panel).TransformBounds(new Rect(new Point(),tracks[i].RenderSize));
            Rect reset=resets[i].TransformToAncestor(panel).TransformBounds(new Rect(new Point(),resets[i].RenderSize));
            Check(bounds.Top>=reset.Bottom && bounds.Bottom<=panel.Height-panel.Padding.Bottom-panel.BorderThickness.Bottom,"compact bars must fit under their reset labels");
          }
        }
      }
    }
    Console.WriteLine("PASS native shared-indicator: all four choices apply across modes, ultra bar exception, compact stale text/bar fit");
  }
  static void ThemeTest(OverlayWindow window) {
    Invoke(window,"SelectTheme","dark");Invoke(window,"SelectMode","full");MenuClick(Field<MenuItem>(window,"fullBothItem"));
    Apply(window,Row("5 ч","30%","25.10","14:59","","warning"),Row("Нед.","10%","01.11","09:59","","critical"));
    AssertReadableColor(window,0,"#E3B382");AssertReadableColor(window,1,"#E6A0A1");
    Invoke(window,"SelectTheme","light");
    Check(Field<string>(window,"effectiveTheme")=="light" && ColorOf(Field<Border>(window,"panel").Background)==ParseColor("#80F3F3F4"),"manual light must apply a half-transparent light panel surface");
    AssertReadableColor(window,0,"#955416");AssertReadableColor(window,1,"#B23B42");
    var menu=Field<ContextMenu>(window,"optionsMenu");
    Check(ColorOf((Brush)menu.Resources["Quota.MenuSurface"])==ParseColor("#FFFFFF") && ColorOf((Brush)menu.Resources["Quota.MenuText"])==ParseColor("#25282D"),"menu resources must switch to readable light colours");
    menu.ApplyTemplate();var shell=VisualTreeHelper.GetChild(menu,0) as Border;
    Check(shell!=null && ColorOf(shell.Background)==ParseColor("#FFFFFF"),"the actual menu template must use live light palette resources");
    menu.Measure(new Size(500,800));menu.Arrange(new Rect(new Point(),menu.DesiredSize));menu.UpdateLayout();
    var menuImage=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth*2),(int)Math.Ceiling(menu.ActualHeight*2),192,192,PixelFormats.Pbgra32);menuImage.Render(menu);
    var menuEncoder=new System.Windows.Media.Imaging.PngBitmapEncoder();menuEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(menuImage));
    using(var output=File.Create(Path.Combine(Path.GetDirectoryName(Field<string>(window,"stateFile")),"theme-menu-light.png")))menuEncoder.Save(output);
    Check(Field<TextBlock[]>(window,"values")[0].Text=="30%" && Field<TextBlock[]>(window,"times")[0].Text=="14:59","theme changes must retain the quota and reset values");
    foreach(string mode in new[]{"full","compact","ultra"}) {
      Invoke(window,"SetMode",mode);
      Check(ColorOf(Field<System.Windows.Shapes.Path>(window,"progressOutline").Stroke)==ParseColor("#955416"),"all modes must use light warning contour colours");
    }
    Apply(window,Row("5 ч","0%","25.10","14:59","","critical"),Row("Нед.","100%","01.11","09:59","","normal"));
    Check(Field<Border[]>(window,"progressFills")[0].Width==32 && ColorOf(Field<System.Windows.Shapes.Path>(window,"progressOutline").Stroke)==ParseColor("#B23B42"),"known zero must retain its full red bar/contour warning in light mode");
    AssertReadableColor(window,1,"#25282D");
    Apply(window,Row("5 ч","—","—","—","","unknown"),Row("Нед.","—","—","—","","unknown"));
    AssertReadableColor(window,0,"#626873");
    Apply(window,Row("5 ч","30%","25.10","14:59","","warning"),Row("Нед.","10%","01.11","09:59","","critical"));
    Invoke(window,"SelectTheme","dark");
    Check(ColorOf(shell.Background)==ParseColor("#292A2D"),"an already constructed menu template must update without being recreated");
    Check(ColorOf(Field<Border>(window,"panel").Background)==ParseColor("#80242526"),"dark background must retain its colour with half transparency");
    AssertReadableColor(window,0,"#E3B382");AssertReadableColor(window,1,"#E6A0A1");
    Console.WriteLine("PASS native theme: light/dark surfaces, readable warnings, menu resources and unchanged quota values");
  }
  static void ThemeAutoTest(ref OverlayWindow window,string directory) {
    window.Close();string config=Path.Combine(directory,"controlled-app.toml");bool windowsLight=true;
    File.WriteAllText(config,"[desktop]\nappearanceTheme = \"dark\"\n");
    window=new OverlayWindow(Path.Combine(directory,"state.json"),new ThemeResolver(config,delegate{return windowsLight;}));
    Known(window);Check(Field<string>(window,"themeMode")=="auto" && Field<string>(window,"effectiveTheme")=="dark","auto must prefer explicit app dark over Windows light");
    windowsLight=false;File.WriteAllText(config,"[desktop]\nappearanceTheme = 'light'\n");Invoke(window,"RefreshTheme",true);
    Check(Field<string>(window,"effectiveTheme")=="light" && Field<TextBlock[]>(window,"values")[0].Text=="100%","app light must override Windows dark without another quota update");
    File.WriteAllText(config,"[desktop]\nappearanceTheme = 'system'\n");Invoke(window,"RefreshTheme",true);
    Check(Field<string>(window,"effectiveTheme")=="dark","app system must follow Windows dark");
    windowsLight=true;Invoke(window,"RefreshTheme",true);Check(Field<string>(window,"effectiveTheme")=="light","system changes must refresh auto without restarting");
    MenuClick(Field<MenuItem>(window,"themeDarkItem"));Invoke(window,"RefreshTheme",true);Check(Field<string>(window,"effectiveTheme")=="dark","manual dark must override app/Windows light");
    File.WriteAllText(config,"[desktop]\nappearanceTheme = 'dark'\n");MenuClick(Field<MenuItem>(window,"themeLightItem"));Invoke(window,"RefreshTheme",true);
    Check(Field<string>(window,"effectiveTheme")=="light","manual light must override app dark");
    MenuClick(Field<MenuItem>(window,"themeAutoItem"));Check(Field<string>(window,"effectiveTheme")=="dark","returning to auto must immediately restore app preference");
    using(var locked=new FileStream(config,FileMode.Open,FileAccess.ReadWrite,FileShare.None))Invoke(window,"RefreshTheme",true);
    Check(Field<string>(window,"effectiveTheme")=="dark","temporary read failures must retain the last known app choice");
    File.WriteAllText(config,"[desktop]\nappearanceTheme = 'light'\n");Invoke(window,"RefreshTheme",false);
    Check(Field<string>(window,"effectiveTheme")=="dark","tracker ticks must respect the theme polling interval");Invoke(window,"RefreshTheme",true);
    Check(Field<string>(window,"effectiveTheme")=="light","the reader must recover after a temporary file failure");
    Console.WriteLine("PASS native theme-auto: explicit app settings, live system fallback, manual overrides, read failure and recovery");
  }
  static void ThemeSettingsTest(ref OverlayWindow window,string directory) {
    File.WriteAllText(Path.Combine(directory,"settings.json"),"{\"other\":\"keep\",\"compact\":true}");
    MenuClick(Field<MenuItem>(window,"themeLightItem"));MenuClick(Field<MenuItem>(window,"themeLightItem"));
    Check(Field<MenuItem>(window,"themeLightItem").IsChecked && !Field<MenuItem>(window,"themeDarkItem").IsChecked && !Field<MenuItem>(window,"themeAutoItem").IsChecked,"theme radio choice cannot turn itself off");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<string>(window,"themeMode")=="light" && Field<string>(window,"effectiveTheme")=="light","manual choice must survive reconstruction");
    var saved=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(directory,"settings.json"))) as Dictionary<string,object>;
    Check(Convert.ToString(saved["other"])=="keep","theme saving must preserve unrelated preferences");
    foreach(string fixture in new[]{"{}","{\"themeMode\":\"invalid\"}","{\"themeMode\":null}","{\"themeMode\":true}"}) {
      window.Close();File.WriteAllText(Path.Combine(directory,"settings.json"),fixture);window=NewWindow(Path.Combine(directory,"state.json"));
      Check(Field<string>(window,"themeMode")=="auto","invalid or missing theme preference must default to auto");
    }
    Console.WriteLine("PASS native theme-settings: persistent exclusive selection, invalid input defaults and unrelated preference preservation");
  }
  static void ThemeParserTest(OverlayWindow window) {
    string[,] cases={
      {"[desktop]\nappearanceTheme = \"light\" # chosen","light"},
      {"desktop.appearanceTheme='dark'","dark"},
      {"['desktop'] # section\n'appearanceTheme' = 'light'","light"},
      {"\uFEFF[desktop]\nappearanceTheme = '''light'''","light"},
      {"[other]\nappearanceTheme='light'","system"},
      {"[desktop.extra]\nappearanceTheme='light'","system"},
      {"note = '''\n[desktop]\nappearanceTheme='light'\n'''\n[desktop]\nappearanceTheme='dark'","dark"},
      {"note = \"\"\"\n[desktop]\nappearanceTheme='light'\n\"\"\"\n[desktop]\nappearanceTheme='system'","system"},
      {"note = \"\"\"C:\\\\\"\"\"\n[desktop]\nappearanceTheme='light'","light"},
      {"[desktop]\nnote = \"# appearanceTheme='light'\"\nappearanceTheme='dark'","dark"},
      {"[desktop]\nappearanceTheme='invalid'","system"},
      {"# [desktop]\n# appearanceTheme='light'","system"}
    };
    for(int i=0;i<cases.GetLength(0);i++)Check(ThemeResolver.ParseAppTheme(cases[i,0])==cases[i,1],"desktop-only appearance parser must handle fixture "+i);
    Console.WriteLine("PASS native theme-parser: scoped desktop setting, quoted keys, comments, BOM and multiline decoys");
  }
  static void StartupDelayTest(OverlayWindow window) {
    var type=typeof(OverlayWindow).Assembly.GetType("QuotaOverlay.AppStartupGate");Check(type!=null,"panel must have an app-opening readiness gate");
    object gate=Activator.CreateInstance(type);var update=type.GetMethod("Ready");
    Func<long,bool,long,bool> ready=delegate(long target,bool open,long now){return (bool)update.Invoke(gate,new object[]{new IntPtr(target),open,now});};
    Check(!ready(0,false,0),"no client window must remain hidden");
    Check(!ready(101,true,1000)&&!ready(101,true,3999)&&ready(101,true,4000),"new client must wait exactly three seconds");
    Check(ready(101,true,5000),"an already open client must stay ready on focus/minimize changes");
    Check(!ready(101,false,6000)&&!ready(101,true,7000)&&ready(101,true,10000),"closing/reopening must start a new delay");
    Check(!ready(202,true,10100)&&ready(202,true,13100),"a replacement client window must get its own startup delay");
    var item=Field<MenuItem>(window,"autostartItem");Check(item.IsCheckable && Convert.ToString(item.Header).Contains("Автозапуск"),"native menu must expose persistent autostart choice");
    Console.WriteLine("PASS native startup-delay: absent app, three-second threshold, reopening and settings entry");
  }
  static void UltraSettingsTest(ref OverlayWindow window,string directory) {
    Invoke(window,"SelectOrientation","vertical");
    Invoke(window,"SelectMode","full");ClickPanel(window);
    Check(Field<string>(window,"presentationMode")=="compact","full must cycle to compact");ClickPanel(window);
    Check(Field<string>(window,"presentationMode")=="ultra","compact must cycle to ultra");
    MenuClick(Field<MenuItem>(window,"weeklyProgressItem"));MenuClick(Field<MenuItem>(window,"fullOffItem"));
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<string>(window,"presentationMode")=="ultra" && Field<string>(window,"contourWindow")=="weekly" && !Field<bool>(window,"showUltraProgress"),"ultra mode and settings must survive reconstruction");
    Check(!Field<bool>(window,"showCompactProgress") && Field<string>(window,"contourWindow")=="weekly","shared off must survive across modes");
    MenuClick(Field<MenuItem>(window,"fullOutlineItem"));
    Apply(window,Row("5 ч","50%","25.10","14:59","","normal"),Row("Нед.","10%","01.11","09:59","","critical"));
    foreach(string mode in new[]{"full","compact","ultra"}) {
      Invoke(window,"SetMode",mode);
      Check(ColorOf(Field<System.Windows.Shapes.Path>(window,"progressOutline").Stroke)==ParseColor("#E6A0A1"),"one weekly contour choice must affect every mode");
    }
    ClickPanel(window);Check(Field<string>(window,"presentationMode")=="full","ultra must cycle back to full");
    MenuClick(Field<MenuItem>(window,"ultraModeItem"));Check(Field<string>(window,"presentationMode")=="ultra","menu must directly select ultra");
    MenuClick(Field<MenuItem>(window,"compactModeItem"));MenuClick(Field<MenuItem>(window,"compactModeItem"));Check(Field<string>(window,"presentationMode")=="compact","repeated direct selection must keep the selected mode");
    window.Close();File.WriteAllText(Path.Combine(directory,"settings.json"),"{\"compact\":false,\"other\":\"preserve\",\"displayMode\":\"invalid\"}");window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<string>(window,"presentationMode")=="full","invalid explicit mode must fall back to legacy compact preference");
    Invoke(window,"SelectMode","ultra");
    var saved=new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(directory,"settings.json"))) as Dictionary<string,object>;
    Check(Convert.ToString(saved["displayMode"])=="ultra" && Convert.ToString(saved["other"])=="preserve","mode saving must retain unrelated preferences");
    Console.WriteLine("PASS native ultra-settings: cycle, direct selection, shared source/indicators and legacy migration");
  }
  static void ViewportTest(OverlayWindow window,string directory) {
    // Exercise the real WPF Window -> presenter -> host -> badge path. Only this
    // process's offscreen, no-activate window is shown; no external UI is touched.
    Field<DispatcherTimer>(window,"tracker").Stop();
    var hook=Field<IntPtr>(window,"eventHook");if(hook!=IntPtr.Zero){Native.UnhookWinEvent(hook);typeof(OverlayWindow).GetField("eventHook",PrivateInstance).SetValue(window,IntPtr.Zero);}
    typeof(OverlayWindow).GetField("started",PrivateInstance).SetValue(window,true);
    Apply(window,Row("5 ч","56%","25.10","14:59","","normal"),Row("Нед.","93%","01.11","09:59","","normal"));
    window.Left=-32000;window.Top=-32000;window.Show();
    var handle=Field<IntPtr>(window,"hwnd");
    foreach(double scale in new[]{1.0,1.25,1.5,2.0})foreach(string choice in new[]{"bars","outline","both","off"})foreach(string mode in new[]{"compact","full","ultra","compact","ultra","full","compact"}) {
      Invoke(window,"SelectFullProgress",choice);
      Invoke(window,"SetMode",mode);
      var placement=new Placement {X=-32000,Y=-32000,Width=46*scale,Height=(mode=="ultra"?Layout.UltraHeight:mode=="compact"?Layout.CompactHeight:Layout.PanelHeight)*scale};
      OverlayWindow.ApplyNativePlacement(handle,placement,true);
      window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));window.UpdateLayout();
      Invoke(window,"SavePreview");
      window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));window.UpdateLayout();
      var host=(FrameworkElement)window.Content;var surface=Field<Grid>(window,"surface");
      Native.Rect client;Native.GetClientRect(handle,out client);
      var source=HwndSource.FromHwnd(handle);double dpi=source.CompositionTarget.TransformToDevice.M22;
      Rect badge=surface.TransformToAncestor(window).TransformBounds(new Rect(new Point(0,0),surface.RenderSize));
      var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(Math.Max(1,(int)Math.Ceiling(window.ActualWidth*3)),Math.Max(1,(int)Math.Ceiling(window.ActualHeight*3)),288,288,PixelFormats.Pbgra32);bitmap.Render(window);
      var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
      using(var stream=File.Create(Path.Combine(directory,"viewport-"+scale+"-"+mode+"-"+choice+".png")))encoder.Save(stream);
      var labels=new List<TextBlock>();foreach(string group in new[]{"values","dates","times","periods"})labels.AddRange(Field<TextBlock[]>(window,group));
      foreach(var label in labels) {
        if(label.Visibility!=Visibility.Visible)continue;
        Rect bounds=label.TransformToAncestor(window).TransformBounds(new Rect(new Point(0,0),label.RenderSize));
        Check(bounds.Left>=-.1 && bounds.Right<=client.Right/dpi+.1 && bounds.Top>=-.1 && bounds.Bottom<=client.Bottom/dpi+.1,"all visible quota labels must fit the actual native viewport; label="+label.Text+" bounds="+bounds+" native height="+client.Bottom/dpi);
      }
      foreach(var bar in Field<Border[]>(window,"progressTracks"))if(bar.Visibility==Visibility.Visible) {
        Rect bounds=bar.TransformToAncestor(window).TransformBounds(new Rect(new Point(),bar.RenderSize));
        Check(bounds.Top>=0 && bounds.Bottom<=client.Bottom/dpi+.01,"visible progress bars must fit actual viewport in every mode");
      }
      Check(badge.Top>=-.01 && Math.Abs(badge.Bottom-client.Bottom/dpi)<.1,"settled frame must fit the actual viewport without clipping its top edge at fractional scale");
    }
    window.Hide();
    Console.WriteLine("PASS native "+(Field<string>(window,"language")=="en"?"viewport-en":Field<string>(window,"effectiveTheme")=="light"?"viewport-light":"viewport")+": real window composition keeps all modes and graphics inside the native client area");
  }
  static void LanguageTest(ref OverlayWindow window,string directory) {
    Known(window);
    string[] before=new[]{Field<TextBlock[]>(window,"values")[0].Text,Field<TextBlock[]>(window,"times")[0].Text,Field<TextBlock[]>(window,"dates")[1].Text};
    Invoke(window,"SelectTheme","light");Invoke(window,"SelectFullProgress","both");
    Invoke(window,"SelectLanguage","en");
    Check(Field<TextBlock[]>(window,"periods")[0].Text=="5 h"&&Field<TextBlock[]>(window,"periods")[1].Text=="Week","English period labels must replace Russian immediately");
    Check(Field<TextBlock[]>(window,"markers")[0].Text=="stale"&&Field<TextBlock>(window,"staleLabel").Text=="stale","both stale presentations must be translated");
    Check(Field<TextBlock[]>(window,"values")[0].Text==before[0]&&Field<TextBlock[]>(window,"times")[0].Text==before[1]&&Field<TextBlock[]>(window,"dates")[1].Text==before[2],"switching language must not change quota or reset values");
    Check(Field<MenuItem>(window,"languageEnglishItem").IsChecked&&!Field<MenuItem>(window,"languageRussianItem").IsChecked,"language choices must be exclusive");
    Check(Convert.ToString(Field<MenuItem>(window,"pauseUpdatesItem").Header)=="Pause quota refresh","action labels must switch immediately");
    foreach(string mode in new[]{"full","compact","ultra"}) {
      Invoke(window,"SelectMode",mode);Known(window);
      var badge=Field<Border>(window,"panel");badge.Measure(new Size(Layout.PanelWidth,badge.Height));badge.Arrange(new Rect(0,0,Layout.PanelWidth,badge.Height));badge.UpdateLayout();
      foreach(string field in new[]{"periods","values","dates","times","markers"})foreach(var label in Field<TextBlock[]>(window,field))if(label.Visibility==Visibility.Visible) {
        var text=new FormattedText(label.Text,CultureInfo.GetCultureInfo("en-US"),label.FlowDirection,new Typeface(label.FontFamily,label.FontStyle,label.FontWeight,label.FontStretch),label.FontSize,label.Foreground);
        Check(text.WidthIncludingTrailingWhitespace<=label.ActualWidth+.05,"English text must fit "+mode+": "+label.Text);
        Check(label.TransformToAncestor(badge).TransformBounds(new Rect(new Point(),label.RenderSize)).Bottom<=badge.ActualHeight+.05,"English labels must fit vertically");
      }
    }
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));Known(window);
    Check(Field<string>(window,"language")=="en"&&Field<string>(window,"themeMode")=="light"&&Field<string>(window,"fullProgressMode")=="both","language must survive restart without resetting theme or indicators");
    Invoke(window,"SelectLanguage","invalid");Check(Field<string>(window,"language")=="en","invalid selection must leave the language unchanged");
    Invoke(window,"SelectLanguage","ru");
    Check(Field<TextBlock[]>(window,"periods")[1].Text=="Нед."&&Field<TextBlock[]>(window,"markers")[0].Text=="устар.","Russian must be restored immediately without a provider refresh");
    Apply(window,Row("15 мин","50%","25.10","14:59","","normal"),Row("Нед.","70%","01.11","09:59","","normal"));
    Invoke(window,"SelectLanguage","en");Check(Field<TextBlock[]>(window,"periods")[0].Text=="15 min","minute windows must translate without relabeling them as five hours");
    Invoke(window,"SelectLanguage","ru");Check(Field<TextBlock[]>(window,"periods")[0].Text=="15 мин","Russian minute duration must restore exactly");
    Console.WriteLine("PASS native language: live translation, unchanged quota, all mode bounds, restart persistence and Russian restoration");
  }
  static void RailTranslationTest(OverlayWindow window) {
    var before=new Native.Point{X=500,Y=200};var after=new Native.Point{X=540,Y=225};bool verified;
    var snapshot=new SidebarControlSnapshot{RootBounds=new Rect(525,212,1200,900)};
    snapshot.Controls.Add(new Rect(531,312,36,36));snapshot.Controls.Add(new Rect(531,1052,36,36));
    var expected=new List<RailRegion>{new RailRegion{Top=100,Bottom=136},new RailRegion{Top=840,Bottom=876}};
    var controls=snapshot.Project(before,after,1200,900,1200,900,1,1,true,out verified,expected);
    Check(controls!=null&&controls.Count==2&&controls[0].Top==100&&controls[1].Top==840,"translation keeps rail coordinates from the same cached document snapshot");
    Check(verified,"translation preserves verified full-client document mapping");
    Check(snapshot.Project(before,after,1200,900,1200,900,1,1,false,out verified)==null,"unverified document cannot infer moving client coordinates");
    Check(snapshot.Project(before,after,1200,900,1200,900,1,1,true,out verified)==null,"moving receipts require a prior verified control map");
    snapshot.Controls[0]=new Rect(531,352,36,36);
    Check(snapshot.Project(before,after,1200,900,1200,900,1,1,true,out verified,expected)==null,"torn/mutated control coordinates cannot renew a moving receipt");
    snapshot.Controls[0]=new Rect(531,312,36,36);
    var baseline=expected;
    for(int step=1;step<=6;step++) {
      snapshot.Controls[0]=new Rect(531,312+2*step,36,36);snapshot.Controls[1]=new Rect(531,1052+2*step,36,36);
      var next=snapshot.Project(before,after,1200,900,1200,900,1,1,true,out verified,baseline);if(next!=null)baseline=new List<RailRegion>(next);
    }
    Check(baseline[0].Top==100&&baseline[1].Top==840,"rounding tolerance must never accumulate across moving receipts");
    snapshot.Controls[0]=new Rect(531,312,36,36);snapshot.Controls[1]=new Rect(531,1052,36,36);
    Check(snapshot.Project(before,after,1200,900,1100,900,1,1,true,out verified)==null,"resize rejects old coordinate frame");
    Check(snapshot.Project(before,after,1200,900,1200,900,1,1.5,true,out verified)==null,"DPI change rejects old coordinate frame");
    var steady=new Native.Point{X=525,Y=212};controls=snapshot.Project(steady,steady,1200,900,1200,900,1,1,false,out verified);
    Check(controls!=null&&verified,"steady full-client document verifies its mapping");
    snapshot.RootBounds=new Rect(525,222,1200,900);
    Check(snapshot.Project(steady,steady,1200,900,1200,900,1,1,true,out verified)==null,"equal native endpoints cannot authorize a displaced full-client cached root");
    snapshot.RootBounds=new Rect(525,262,1200,850);snapshot.Controls.Clear();snapshot.Controls.Add(new Rect(531,362,36,36));
    controls=snapshot.Project(steady,steady,1200,900,1200,900,1,1,false,out verified);
    Check(controls!=null&&controls.Count==1&&controls[0].Top==150&&!verified,"steady inset document retains original client projection without authorizing motion reuse");
    Check(snapshot.Project(steady,steady,1200,900,1200,900,1,1,true,out verified)==null,"a known full-client document cannot become an inset map while cached bounds lag resizing");
    Known(window);Invoke(window,"SavePreview");Console.WriteLine("PASS native rail-translation: coherent coordinates, trusted document mapping, shape/DPI rejection and inset fallback");
  }
  static void RailOverflowTest(OverlayWindow window) {
    var canvas=new Canvas{ClipToBounds=false};var group=new GroupBox{Width=100,Height=300,ClipToBounds=false};Canvas.SetLeft(group,100);
    var content=new Canvas{ClipToBounds=false};var button=new Button{Content="Fixture",Width=30,Height=30};Canvas.SetLeft(button,-100);Canvas.SetTop(button,100);content.Children.Add(button);group.Content=content;canvas.Children.Add(group);
    var owner=new Window{Left=-28000,Top=-28000,Width=400,Height=900,Opacity=0,ShowActivated=false,ShowInTaskbar=false,Content=canvas};
    try {
      owner.Show();owner.UpdateLayout();var handle=new WindowInteropHelper(owner).Handle;
      var peer=System.Windows.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(button);var b=peer.GetBoundingRectangle();var g=System.Windows.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(group).GetBoundingRectangle();
      Check(!g.Contains(b),"fixture control lies outside its container bounds");double scale=Native.GetDpiForWindow(handle)/96.0;
      var task=System.Threading.Tasks.Task.Factory.StartNew(delegate {int visited;return SidebarGeometrySource.MeasureControls(System.Windows.Automation.AutomationElement.FromHandle(handle),b.X-3*scale,b.Y-100*scale,900*scale,scale,0,out visited);});
      var frame=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)};timer.Tick+=delegate{if(task.IsCompleted)frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);timer.Stop();
      var controls=task.GetAwaiter().GetResult();Check(controls!=null&&controls.Count>0,"rail query must detect a control outside its parent bounds");
      Known(window);Invoke(window,"SavePreview");Console.WriteLine("PASS native rail-overflow: off-rail containers do not mask rail controls");
    } finally {owner.Close();}
  }
  static void ResizeFollowTest() {
    foreach(double scale in new[]{1.0,1.25,1.5,2.0})foreach(int direction in new[]{-1,1})foreach(bool topEdge in new[]{false,true}) {
      int originalHeight=direction>0?900:1100;var target=new IntPtr(42);
      Func<int,List<RailRegion>> controls=delegate(int h){return new List<RailRegion>{new RailRegion{Top=80*scale,Bottom=120*scale},new RailRegion{Top=(h-60)*scale,Bottom=(h-20)*scale}};};
      var sample=new SidebarGeometrySource.Sample{Target=target,Width=(int)(1200*scale),Height=(int)(originalHeight*scale),Scale=scale,At=1000,Verified=true,Controls=controls(originalHeight)};
      var previous=new SidebarGeometrySource.Sample{Target=target,Width=sample.Width,Height=(int)((originalHeight-4*direction)*scale),Scale=scale,At=984,Verified=true,Controls=controls(originalHeight-4*direction)};
      sample.FooterAnchored=SidebarGeometrySource.FooterTracksResize(previous,sample);
      Check(sample.FooterAnchored,"two matching full-client receipts must establish fixed navigation and a bottom-anchored footer");
      Check(SidebarGeometrySource.ProjectAnchoredReceipt(sample,sample.Width,sample.Width,sample.Height+20)!=null,"confirmed vertical-only receipts can project their footer");
      Check(SidebarGeometrySource.ProjectAnchoredReceipt(sample,sample.Width,sample.Width+20,sample.Height+20)==null,"diagonal resizing cannot authorize a map at an unmeasured width");
      Check(SidebarGeometrySource.ProjectAnchoredReceipt(sample,sample.Width+20,sample.Width+20,sample.Height+20)==null,"a raw receipt must match the native width before it can replace conservative geometry");
      for(int step=1;step<=24;step++) {
        int h=originalHeight+step*direction*4;double origin=100-(topEdge?(h-originalHeight)*scale:0);
        if(step%6==0){var next=new SidebarGeometrySource.Sample{Target=target,Width=(int)(1200*scale),Height=(int)(h*scale),Scale=scale,At=1000+step*16,Verified=true,Controls=controls(h)};next.FooterAnchored=SidebarGeometrySource.FooterTracksResize(sample,next);sample=next;}
        var current=SidebarGeometrySource.CurrentControls(sample,target,(int)(1200*scale),(int)(h*scale),scale,1000+step*16);
        var place=Layout.PlaceInAvailableRail(-1920,origin,1200*scale,h*scale,scale,"ultra",current,.93,true,true);
        double expected=Layout.PlaceInAvailableRail(-1920,origin,1200*scale,h*scale,scale,"ultra",controls(h),.93,true,true).Y;
        Check(place.Visible&&Math.Abs(place.Y-expected)<.01,"pinned panel must follow each resize pixel instead of waiting for the next cached footer, step "+step+", actual="+place.Y+", expected="+expected);
        Check(place.Y+place.Height<=origin+(h-60-4)*scale+.01,"continuous resize placement must stay above the actual footer controls");
      }
      var changed=new SidebarGeometrySource.Sample{Target=target,Width=sample.Width,Height=sample.Height+(int)(20*scale),Scale=scale,At=sample.At+16,Verified=true,Controls=controls((int)(sample.Height/scale)+20)};
      changed.Controls[0].Top+=10*scale;changed.Controls[0].Bottom+=10*scale;
      Check(!SidebarGeometrySource.FooterTracksResize(sample,changed),"a changed navigation layout must revoke the anchoring model");
      changed.Verified=false;Check(!SidebarGeometrySource.FooterTracksResize(sample,changed),"unverified maps must never authorize projection");
    }
    Console.WriteLine("PASS native resize-follow: both edges, grow/shrink, cache refreshes, four DPI scales and footer clearance");
  }
  static void RailResizeTest(OverlayWindow window) {
    var controls=new List<RailRegion>{new RailRegion{Top=80,Bottom=120},new RailRegion{Top=840,Bottom=880}};
    foreach(double scale in new[]{1.0,1.25,1.5,2.0}) {
      var scaled=new List<RailRegion>();foreach(var c in controls)scaled.Add(new RailRegion{Top=c.Top*scale,Bottom=c.Bottom*scale});
      foreach(double delta in new[]{-140.0,140.0}) {
        var envelope=SidebarControlSnapshot.ResizeEnvelope(scaled,delta*scale);
        for(int i=0;i<scaled.Count;i++)foreach(double fraction in new[]{0.0,.5,1.0}) {
          double movement=i==0?0:delta*scale*fraction;
          double top=scaled[i].Top+movement,bottom=scaled[i].Bottom+movement;
          Check(envelope[i].Top<=top&&envelope[i].Bottom>=bottom,"resize envelope reserves fixed, proportional and bottom-anchored controls at every DPI");
        }
        Check(envelope[0].Top==scaled[0].Top&&envelope[0].Bottom==scaled[0].Bottom,"growing the window never moves fixed upper navigation into the free slot");
      }
      Check(scaled[0].Top==80*scale,"resize projection never mutates the measured map");
    }
    var sample=new SidebarGeometrySource.Sample{Target=new IntPtr(42),Width=1200,Height=900,Scale=1,At=1000,Verified=true,Controls=controls};
    var growthMap=SidebarControlSnapshot.ResizeEnvelope(new List<RailRegion>{new RailRegion{Top=80,Bottom=720},new RailRegion{Top=1120,Bottom=1160}},400);
    var growthPlacement=Layout.PlaceInAvailableRail(0,0,1200,1600,1,"full",growthMap,null);
    Check(growthPlacement.Visible&&growthPlacement.Mode=="full","increasing available window height cannot falsely erase the existing free slot");
    Check(SidebarGeometrySource.CurrentControls(sample,new IntPtr(42),800,760,1,1500)!=null,"resize retains a fresh verified rail map");
    Check(SidebarGeometrySource.CurrentControls(sample,new IntPtr(43),800,760,1,1500)==null,"another target never reuses a resize map");
    Check(SidebarGeometrySource.CurrentControls(sample,new IntPtr(42),800,760,1.5,1500)==null,"DPI change requires a new measurement");
    Check(SidebarGeometrySource.CurrentControls(sample,new IntPtr(42),800,760,1,4001)==null,"resize never extends the existing freshness bound");
    sample.Verified=false;
    Check(SidebarGeometrySource.CurrentControls(sample,new IntPtr(42),800,760,1,1500)==null,"an inset or unverified document cannot authorize resize projection");
    var origin=new Native.Point{X=0,Y=0};bool verified;
    var snapshot=new SidebarControlSnapshot{RootBounds=new Rect(0,0,1200,900)};
    snapshot.Controls.Add(new Rect(5,80,36,40));snapshot.Controls.Add(new Rect(5,840,36,40));
    var measured=snapshot.Project(origin,origin,1200,1000,1200,1040,1,1,true,out verified,controls);
    Check(measured!=null&&verified,"a fresh full-client cache remains usable while native height changes during measurement");
    Check(measured[1].Top<=840&&measured[1].Bottom>=1020,"vertical receipt reserves the bottom control's movement to the current height");
    Check(snapshot.Project(origin,origin,1200,1000,1200,1040,1,1,false,out verified)==null,"unknown root mapping cannot authorize resizing receipts");
    foreach(double scale in new[]{1.0,1.25,1.5,2.0})foreach(int delta in new[]{-40,40}) {
      snapshot.RootBounds=new Rect(0,0,1200*scale,900*scale);snapshot.Controls.Clear();snapshot.Controls.Add(new Rect(5*scale,80*scale,36*scale,40*scale));snapshot.Controls.Add(new Rect(5*scale,840*scale,36*scale,40*scale));
      var expected=new List<RailRegion>{new RailRegion{Top=80*scale,Bottom=120*scale},new RailRegion{Top=840*scale,Bottom=880*scale}};
      measured=snapshot.Project(origin,origin,(int)(1200*scale),(int)(900*scale),(int)(1200*scale),(int)((900+delta)*scale),scale,scale,true,out verified,expected);
      Check(measured!=null&&measured[1].Top<=(840+delta)*scale&&measured[1].Bottom>=(880+delta)*scale,"fresh vertical receipts cover the actual bottom control during grow and shrink at every DPI");
      Check(measured[0].Top==80*scale&&measured[0].Bottom==120*scale,"uncertainty never expands verified upper navigation during vertical resizing");
    }
    snapshot.RootBounds=new Rect(0,50,1200,900);
    Check(snapshot.Project(origin,origin,1200,1000,1200,1040,1,1,true,out verified)==null,"a displaced document cannot be accepted as a vertical resize");
    Known(window);Invoke(window,"SavePreview");Console.WriteLine("PASS native rail-resize: conservative occupied regions, target/DPI/freshness boundaries and unchanged measured map");
  }
  static void HeaderGeometryTest(OverlayWindow window) {
    foreach(double dpi in new[]{1.0,1.25,1.5,2.0}) {
      Func<int,int,int,int,Rect> box=(x,y,w,h)=>new Rect(x*dpi,y*dpi,w*dpi,h*dpi);
      var menu=HeaderSlot.Menu(box(102,6,264,24),990*dpi,dpi,0);
      var full=menu.Place(-1920,70,(int)(990*dpi),900,dpi,"full",374,156,54);
      Check(full.Visible&&full.Mode=="full"&&full.X==-1920+374*dpi&&full.Y==70+3*dpi&&full.Height==30*dpi,"menu position relative to the measured bar");
      foreach(string size in new[]{"full","compact","ultra"})foreach(double fraction in new[]{0.0,.4,1.0}) {
        int width=(int)(990*dpi);
        var moved=menu.Place(-1920,70,width,900,dpi,size,374,156,54,fraction);
        Check(Math.Abs(moved.X-(-1920+menu.Start+(menu.End-menu.Start-moved.Width)*fraction))<.01&&moved.Y==full.Y,"resize respects saved horizontal position");
        Check(Math.Abs(menu.PositionForLeft(moved.X+1920,width,moved.Width).Value-fraction)<.001,"pointer offset round trips");
        Check(menu.PositionForLeft(-100,width,moved.Width)==0&&menu.PositionForLeft(5000,width,moved.Width)==1,"drag clamps at both ends");
      }
      var smallMenu=HeaderSlot.Menu(box(102,6,264,24),480*dpi,dpi,0);
      Check(!smallMenu.Place(0,0,(int)(480*dpi),800,dpi,"full",374,156,54).Visible,"never overlap caption buttons on a minimum width window");
      var inset=HeaderSlot.Menu(box(102,6,264,24),990*dpi,dpi,650*dpi);
      Check(inset.Place(0,0,(int)(990*dpi),800,dpi,"full",374,156,54).Mode=="compact","respect real caption buttons wider than default");
      Check(inset.Place(0,0,(int)(990*dpi),800,dpi,"ultra",374,156,54).Mode=="ultra","ultra remains small when there is more room");
      var live=new List<Rect>{box(344,45,154,28),box(1623,45,28,28),box(1657,45,28,28),box(1693,45,28,28)};
      var contents=new List<Rect>(live){box(336,36,1351,46),box(351,50,120,17)};
      var actual=HeaderSlot.Chat(box(330,36,1406,46),live,contents,dpi);
      Check(actual.Start==510*dpi&&actual.End==1615*dpi,"toolbar containing the chat title is not a right-side action");
      var buttons=new List<Rect>{box(8,45,28,28),box(38,45,145,28),box(366,45,28,28)};
      var header=HeaderSlot.Chat(box(0,36,480,46),buttons,buttons,dpi);
      var partial=header.Place(60,80,(int)(480*dpi),900,dpi,"full",374,156,54);
      Check(partial.Visible&&partial.Mode=="compact"&&partial.Y==80+44*dpi&&partial.X+partial.Width<=60+358*dpi,"collapsed sidebar leaves space for both readings and times");
      var split=new List<Rect>{box(254,45,156,28),box(500,45,28,28),box(932,45,28,28)};
      var chat=HeaderSlot.Chat(box(240,36,750,46),split,split,dpi);
      Check(chat.Place(0,0,(int)(990*dpi),900,dpi,"full",374,156,54).Mode=="ultra","fit the smallest view beside an open editor");
      split.RemoveAt(1);
      chat=HeaderSlot.Chat(box(240,36,750,46),split,split,dpi);
      Check(chat.Place(0,0,(int)(990*dpi),900,dpi,"full",374,156,54).Mode=="full","restore full after editor closes");
      Check(chat.Place(0,0,(int)(990*dpi),900,dpi,"compact",374,156,54).Mode=="compact","preferred compact stays compact on a wide window");
      Check(HeaderSlot.Chat(box(240,36,750,46),new List<Rect>(),split,dpi)==null,"never place against a missing chat title");
    }
    Known(window);Console.WriteLine("PASS native header-geometry");
  }
  static void HeaderResizeTest(OverlayWindow window) {
    var target=new IntPtr(42);
    var snapshot=new HeaderGeometrySource.Sample{Target=target,Width=990,Scale=1,Row="menu",At=500,Slot=new HeaderSlot(374,844,18)};
    for(int i=1;i<=250;i++) {
      int width=990-i*2;
      var slot=snapshot.Resolve(target,width,1,"menu",500+i*4);
      var placement=slot.Place(i,-i,width,900+i,1,"full",374,156,54);
      Check(slot.End==width-146,"keep a safe margin as system buttons move");
      Check(placement.Visible==(width>=574),"smallest available placement threshold");
      if(placement.Visible)Check(placement.Y==3-i&&placement.X==374+i&&placement.X+placement.Width<=i+width-146,"no motion lag or overlap");
    }
    Check(snapshot.Resolve(target,990,1,"menu",2501)==null,"expired measurement");
    Check(snapshot.Resolve(target,990,1.25,"menu",550)==null,"DPI change");
    Check(snapshot.Resolve(new IntPtr(43),990,1,"menu",550)==null,"other window");
    Check(snapshot.Resolve(target,990,1,"chat",550)==null,"other row");
    snapshot.Row="chat";
    Check(snapshot.Resolve(target,1000,1,"chat",550).End==844,"chat growth cannot cross an unmeasured split editor");
    foreach(string row in new[]{"menu","chat"}) {
      var moving=new HeaderGeometrySource.Sample{Target=target,Width=1736,Scale=1,Row=row,At=500,Slot=new HeaderSlot(510,1590,59)};
      for(int i=1;i<=480;i++) {
        int width=1736-(i<240?i:480-i)*3;
        var slot=moving.Resolve(target,width,1,row,500+16*i,true);
        Check(slot!=null&&slot.Place(0,0,width,650,1,"full",374,156,54).Visible,"continuous horizontal drag must not blink at "+i);
        Check(slot.End<=width-146&&slot.Start==510,"no transient overlap");
      }
      Check(moving.Resolve(target,1736,1,row,8300)!=null,"allow final measurement to arrive after drag");
      Check(moving.Resolve(target,1736,1,row,8700)==null,"stalled reader expires after drag");
      Check(moving.Resolve(target,1736,1,row,8800,true)==null,"new resize cannot revive an expired sample");
    }
    Known(window);Console.WriteLine("PASS native header-resize");
  }
  static void HeaderSettingsTest(ref OverlayWindow window,string directory) {
    Invoke(window,"SetupTrayMenu");
    var choices=Field<List<MenuItem>>(window,"placementChoices");
    var modes=Field<List<MenuItem>>(window,"modeChoices");
    Check(choices.Count==6&&modes.Count==6,"same choices from tray and panel");
    Check(Field<string>(window,"headerPlacement")=="menu"&&Field<string>(window,"headerMode")=="full","new user defaults");
    var directions=Field<List<MenuItem>>(window,"orientationChoices");
    Check(directions.Count==4&&directions.Count(i=>i.IsChecked&&(string)i.Tag=="horizontal")==2,"both menus indicate horizontal");
    Check(choices.All(i=>(string)i.Tag!="placement_menu"||(string)i.Header=="На верхней панели"),"top bar label");
    MenuClick(choices.Last(i=>(string)i.Tag=="placement_chat"));
    MenuClick(modes.First(i=>(string)i.Tag=="compact"));
    Check(choices.Count(i=>i.IsChecked&&(string)i.Tag=="placement_chat")==2&&modes.Count(i=>i.IsChecked&&(string)i.Tag=="compact")==2,"menu and tray checkmarks match");
    Invoke(window,"SelectLanguage","en");
    Check(choices.All(i=>(string)i.Tag!="placement_chat"||(string)i.Header=="After the chat title"),"live translation");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<string>(window,"headerPlacement")=="chat"&&Field<string>(window,"headerMode")=="compact","persist both settings");
    MenuClick(Field<List<MenuItem>>(window,"orientationChoices").First(i=>(string)i.Tag=="vertical"));
    Check(Field<string>(window,"orientation")=="vertical"&&Field<string>(window,"headerPlacement")=="free","vertical floats");
    Check(Field<List<MenuItem>>(window,"placementChoices").All(i=>i.Visibility==Visibility.Collapsed),"no dead side rail toggle or horizontal anchors in vertical");
    Check(Field<MenuItem>(window,"detailsItem").Visibility==Visibility.Collapsed,"only horizontal has details");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<string>(window,"orientation")=="vertical","vertical persists");
    Invoke(window,"SelectOrientation","horizontal");
    Check(Field<string>(window,"headerPlacement")=="chat"&&Field<MenuItem>(window,"detailsItem").Visibility==Visibility.Visible,"restore chat anchor and details");
    Invoke(window,"SelectHeaderPlacement","free");
    Check(Field<string>(window,"orientation")=="horizontal","free horizontal stays horizontal");
    Invoke(window,"SelectHeaderPlacement","menu");
    Check(Field<string>(window,"headerMode")=="compact","row selection does not change mode");
    window.Close();File.WriteAllText(Path.Combine(directory,"settings.json"),"{\"sidebarPinned\":false,\"floatingX\":0.2,\"floatingY\":0.7}");
    window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<string>(window,"headerPlacement")=="free"&&Field<double?>(window,"floatingX")==.2&&Field<double?>(window,"floatingY")==.7,"preserve saved floating placement on migration");
    Check(Field<string>(window,"orientation")=="vertical","pre-orientation free view stays vertical");
    window.Close();File.WriteAllText(Path.Combine(directory,"settings.json"),"{\"headerPlacement\":\"chat\",\"headerMode\":\"partial\"}");
    window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<string>(window,"orientation")=="horizontal"&&Field<string>(window,"headerPlacement")=="chat"&&Field<string>(window,"headerMode")=="compact","beta 1 migration");
    Invoke(window,"SetupTrayMenu");
    var resets=Field<List<MenuItem>>(window,"resetPositionItems");
    Check(resets.Count==2&&resets.All(i=>i.Visibility==Visibility.Visible),"chat anchor can reset from both menus");
    MenuClick(resets.Last());
    Check(resets.All(i=>i.Visibility==Visibility.Collapsed)&&Field<string>(window,"headerPlacement")=="menu","tray reset returns to the top bar");
    Invoke(window,"SelectHeaderPlacement","chat");Invoke(window,"SelectOrientation","vertical");
    Check(resets.All(i=>i.Visibility==Visibility.Visible),"vertical placement can reset");
    MenuClick(resets.First());
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<string>(window,"orientation")=="horizontal"&&Field<string>(window,"headerPlacement")=="menu"&&Field<string>(window,"headerMode")=="compact","reset overrides last chat anchor but preserves horizontal size");
    typeof(OverlayWindow).GetField("topBarPosition",PrivateInstance).SetValue(window,(double?).4);
    Invoke(window,"SaveDragPosition");
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<double?>(window,"topBarPosition")==.4,"dragged location persists across restarts");
    Invoke(window,"SetupTrayMenu");
    var trayReset=Field<List<MenuItem>>(window,"resetPositionItems").Last();
    Check(trayReset.Visibility==Visibility.Visible,"dragged top bar exposes reset");
    MenuClick(trayReset);
    window.Close();window=NewWindow(Path.Combine(directory,"state.json"));
    Check(Field<double?>(window,"topBarPosition")==null&&Field<string>(window,"headerPlacement")=="menu","reset location persists on top");
    Known(window);Console.WriteLine("PASS native header-settings");
  }
  static void HeaderVisualTest(OverlayWindow window,string directory) {
    Invoke(window,"SetShowResets",true);Invoke(window,"SetShowCredits",true);
    Invoke(window,"SelectTheme","dark");Invoke(window,"SetSidebarOpacity",100);
    var first=Row("5 ч","64%","12.12","18:40","","normal");
    var weekly=Row("Нед.","95%","19.12","07:01","","normal");
    var message=new Dictionary<string,object>{{"rows",new object[]{first,weekly}},
      {"credits",new Dictionary<string,object>{{"display","300k"},{"balance","300000"},{"tone","normal"}}},
      {"resets",new Dictionary<string,object>{{"availableCount",1},{"date","26.12"},{"time","09:18"},{"tone","normal"}}}};
    Invoke(window,"Apply",message);
    foreach(string mode in new[]{"full","compact","ultra"}) {
      typeof(OverlayWindow).GetField("activeHeaderMode",PrivateInstance).SetValue(window,mode);
      Field<System.Windows.Shapes.Ellipse>(window,"updateDot").Visibility=Visibility.Visible;
      Invoke(window,"SavePreview");
      var visual=(FrameworkElement)((QuotaVisualHost)window.Content).Child;
      Check(visual.Width==(mode=="full"?374:mode=="compact"?156:54)&&visual.Height==30,"header dimensions");
      Check(visual.ContextMenu==Field<ContextMenu>(window,"optionsMenu")&&visual.ContextMenu.PlacementTarget==visual,"right-click uses actual header");
      string summary=System.Windows.Automation.AutomationProperties.GetName(visual);
      foreach(string text in new[]{"300000","09:18","64%","95%","07:01","18:40","Доступно обновление"})Check(summary.Contains(text),"missing detail "+text);
      var details=(Border)Method("BuildHeaderDetails").Invoke(window,null);
      details.Measure(new Size(266,600));details.Arrange(new Rect(new Point(),details.DesiredSize));details.UpdateLayout();
      Check(((StackPanel)details.Child).Children.Count>=6,"full details for compact presentation");
      File.Copy(Path.Combine(directory,"panel.png"),Path.Combine(directory,"header-"+mode+".png"),true);
    }
    first["unlimited"]=true;first["value"]="∞";first["remaining"]=null;
    Invoke(window,"Apply",message);Invoke(window,"SetQuotaVisibility","auto");
    Check((double)Method("HeaderPanelWidth").Invoke(window,new object[]{"compact"})==84,"automatic weekly only");
    Check((double)Method("HeaderPanelWidth").Invoke(window,new object[]{"ultra"})==46,"one weekly bar fits 46 DIP");
    Invoke(window,"SavePreview");File.Copy(Path.Combine(directory,"panel.png"),Path.Combine(directory,"header-weekly-ultra.png"),true);
    typeof(OverlayWindow).GetField("activeHeaderMode",PrivateInstance).SetValue(window,"full");
    Invoke(window,"SetShowCredits",false);
    Field<System.Windows.Shapes.Ellipse>(window,"updateDot").Visibility=Visibility.Collapsed;
    var reset=(Dictionary<string,object>)message["resets"];
    reset["date"]="—";reset["time"]="—";reset["tone"]="unknown";
    Invoke(window,"Apply",message);Invoke(window,"SavePreview");
    var summaryWithoutExpiry=(string)Method("HeaderSummary").Invoke(window,null);
    Check(summaryWithoutExpiry.Contains("↻ 1")&&summaryWithoutExpiry.Contains("Срок не указан")&&!summaryWithoutExpiry.Contains("—"),"missing expiry is separate from hidden short quota");
    Check(Field<TextBlock>(window,"resetsPanelDate").Visibility==Visibility.Collapsed&&Field<TextBlock>(window,"resetsPanelTime").Visibility==Visibility.Collapsed,"no placeholder pair in the vertical view");
    File.Copy(Path.Combine(directory,"panel.png"),Path.Combine(directory,"header-no-expiry.png"),true);
    reset["date"]="26.12.2026";reset["time"]="09:18";reset["tone"]="normal";
    Invoke(window,"Apply",message);
    Check(((string)Method("HeaderSummary").Invoke(window,null)).Contains("09:18"),"a recovered reset time is shown again");
    Invoke(window,"SetQuotaVisibility","both");Invoke(window,"SelectLanguage","en");Invoke(window,"SelectTheme","light");
    Check(((string)Method("HeaderSummary").Invoke(window,null)).Contains("∞"),"explicit infinity");
    typeof(OverlayWindow).GetField("activeHeaderMode",PrivateInstance).SetValue(window,null);Invoke(window,"RefreshHeaderPanel");
    Check(((QuotaVisualHost)window.Content).Child==Field<Grid>(window,"surface"),"restore normal floating content");
    Console.WriteLine("PASS native header-visual");
  }
  static void TargetIdentityTest(OverlayWindow window) {
    // Deliberately named ChatGPT.exe, but outside the verified application
    // package: reject it, without enumerating all processes on each frame.
    IntPtr own=CreateWindowEx(0x08000080,"STATIC","Own target identity fixture",0x90000000u,-32000,-32000,100,100,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
    try {
      Check(own!=IntPtr.Zero,"own offscreen identity fixture exists");
      var method=Method("IsTarget");
      Check(!(bool)method.Invoke(window,new object[]{own}),"same filename outside trusted package is rejected");
      double cpu=System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds;
      for(int i=0;i<50;i++)Check(!(bool)method.Invoke(window,new object[]{own}),"untrusted process stays rejected");
      cpu=System.Diagnostics.Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds-cpu;
      Check(cpu<250,"50 identity checks must not enumerate process modules on the GUI thread; cpuMs="+cpu);
      Known(window);Invoke(window,"SavePreview");
      Console.WriteLine("PASS native target-identity: rejects untrusted ChatGPT filename with bounded GUI CPU; cpuMs="+cpu);
    } finally {if(own!=IntPtr.Zero)DestroyWindow(own);}
  }
  static void SnapPreviewTest(OverlayWindow window) {
    var screen=new Native.Rect{Left=-2560,Top=0,Right=0,Bottom=1440};
    var bar=new Native.Rect{Left=-2560,Top=0,Right=-1,Bottom=540};
    Check(SidebarSnapPreview.Matches(true,true,"XamlExplorerHostIslandWindow",2621600,bar,screen),"recorded Snap preview hides the independent sidebar");
    Check(!SidebarSnapPreview.Matches(true,true,"XamlExplorerHostIslandWindow",2621608,bar,screen),"ordinary dragging with topmost Snap hint retains the sidebar");
    Check(!SidebarSnapPreview.Matches(false,true,"XamlExplorerHostIslandWindow",2621600,bar,screen),"stationary windows never use the drag preview rule");
    Check(!SidebarSnapPreview.Matches(true,false,"XamlExplorerHostIslandWindow",2621600,bar,screen),"a spoofed shell class is rejected");
    Check(!SidebarSnapPreview.Matches(true,true,"OtherXamlWindow",2621600,bar,screen),"unrelated shell classes are rejected");
    Check(!SidebarSnapPreview.Matches(true,true,"XamlExplorerHostIslandWindow",0,bar,screen),"unknown shell style does not authorize hiding");
    var other=screen;other.Left=0;other.Right=2560;
    Check(!SidebarSnapPreview.Matches(true,true,"XamlExplorerHostIslandWindow",2621600,bar,other),"another monitor cannot hide this sidebar");
    bar.Top=100;
    Check(!SidebarSnapPreview.Matches(true,true,"XamlExplorerHostIslandWindow",2621600,bar,screen),"ordinary floating shell islands do not match a top-edge Snap bar");
    Known(window);Invoke(window,"SavePreview");Console.WriteLine("PASS native snap-preview: recorded preview, ordinary drag, trusted shell, monitor and stationary boundaries");
  }
  [STAThread] public static int Main(string[] args) {
    if(args.Length==1&&args[0]=="motion-fixture")return MotionFixture();
    Application app=null;OverlayWindow window=null;
    try {
      Check(args.Length==2,"expected scenario and unique temporary state directory");
      string directory=Path.GetFullPath(args[1]);Directory.CreateDirectory(directory);
      app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
      window=NewWindow(Path.Combine(directory,"state.json"));
      AssertUnshown(window);
      switch(args[0]) {
        case "rail-resize":RailResizeTest(window);break;
        case "resize-follow":ResizeFollowTest();break;
        case "rail-translation":RailTranslationTest(window);break;
        case "rail-overflow":RailOverflowTest(window);break;
        case "header-geometry":HeaderGeometryTest(window);break;
        case "header-resize":HeaderResizeTest(window);break;
        case "header-settings":HeaderSettingsTest(ref window,directory);break;
        case "header-visual":HeaderVisualTest(window,directory);break;
        case "sidebar-opacity":SidebarOpacityTest(ref window,directory);break;
        case "floating-native":FloatingNativeTest(window);break;
        case "floating-panel":FloatingPanelTest(ref window,directory);break;
        case "live-tray":LiveTrayTest(ref window,directory);break;
        case "tray-menu":TrayMenuTest(window);break;
        case "snap-preview":SnapPreviewTest(window);break;
        case "target-identity":TargetIdentityTest(window);break;
        case "layout":LayoutTest(window);break;
        case "language":LanguageTest(ref window,directory);break;
        case "tones":ToneTest(window);break;
        case "unknown":UnknownTest(window);break;
        case "protocol":ProtocolTest(window);break;
        case "compact":CompactTest(window);break;
        case "ultra":UltraTest(window);break;
        case "ultra-settings":UltraSettingsTest(ref window,directory);break;
        case "shared-indicator":SharedIndicatorTest(window);break;
        case "theme":ThemeTest(window);break;
        case "theme-auto":ThemeAutoTest(ref window,directory);break;
        case "theme-settings":ThemeSettingsTest(ref window,directory);break;
        case "theme-parser":ThemeParserTest(window);break;
        case "startup-delay":StartupDelayTest(window);break;
        case "toggle":ToggleTest(ref window,directory);break;
        case "settings":SettingsTest(ref window,directory);break;
        case "input":InputTest(window);break;
        case "styles":StylesTest(window);break;
        case "tooltip":TooltipTest(window);break;
        case "progress":ProgressTest(window);break;
        case "progress-settings":ProgressSettingsTest(ref window,directory);break;
        case "contour":ContourTest(window);break;
        case "menu-actions":MenuActionsTest(window);break;
        case "full-indicator":FullIndicatorTest(ref window,directory);break;
        case "full-migration":FullMigrationTest(ref window,directory);break;
        case "menu-placement":MenuPlacementTest(window);break;
        case "menu-dismiss":MenuDismissTest(window);break;
        case "menu-layer":MenuLayerTest(window);break;
        case "focus-persistence":FocusPersistenceTest(window);break;
        case "motion":MotionTest(window,directory);break;
        case "motion-hook":MotionHookTest(window);break;
        case "updates":UpdatesTest(window);break;
        case "pro-display":ProDisplayTest(window,directory);break;
        case "resets":ResetsTest(window);break;
        case "resets-panel":ResetsPanelTest(ref window,directory);break;
        case "credits-panel":CreditsPanelTest(ref window,directory);break;
        case "spacing":SpacingTest(window);break;
        case "taskbar-settings":TaskbarSettingsTest(ref window,directory);break;
        case "taskbar-recreation":TaskbarRecreationTest(window,directory);break;
        case "transparency":TransparencyTest(ref window,directory);break;
        case "combined-zero":CombinedZeroTest(ref window,directory);break;
        case "resize-aspect":ResizeAspectTest(window);break;
        case "resize-native":ResizeNativeTest(window);break;
        case "viewport":ViewportTest(window,directory);break;
        case "viewport-light":Invoke(window,"SelectTheme","light");ViewportTest(window,directory);break;
        case "viewport-en":Invoke(window,"SelectTheme","light");Invoke(window,"SelectLanguage","en");ViewportTest(window,directory);break;
        default:throw new Exception("unknown native test scenario "+args[0]);
      }
      AssertUnshown(window,args[0]=="floating-native"||args[0]=="styles"||args[0]=="resize-native"||args[0]=="viewport"||args[0]=="viewport-light"||args[0]=="viewport-en"||args[0]=="focus-persistence"||args[0]=="motion"||args[0]=="motion-hook"||args[0]=="taskbar-recreation");
      return 0;
    } catch(Exception error) {
      // Avoid an unhandled .NET Framework exception invoking Windows Error Reporting.
      Console.Error.WriteLine(error.ToString());return 1;
    } finally {
      try {if(window!=null)window.Close();}catch(Exception error){Console.Error.WriteLine(error.ToString());}
      try {if(app!=null)app.Shutdown();}catch(Exception error){Console.Error.WriteLine(error.ToString());}
    }
  }
}
