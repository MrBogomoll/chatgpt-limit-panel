using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;

namespace QuotaOverlay {
  public partial class OverlayWindow {
    // Both presentations use the same normalized values and theme as the
    // floating panel. Only the child of the DPI-aware visual host changes.
    HeaderVisual headerVisual;
    System.Windows.Controls.Primitives.Popup headerDetails;
    MenuDismissWatcher headerDetailsDismiss;
    FrameworkElement CurrentPanelVisual {get{return (FrameworkElement)((QuotaVisualHost)Content).Child;}}

    double HeaderPanelWidth(string mode) {
      if(mode=="ultra")return ShortLayout==1?46:54;
      if(mode=="compact")return ShortLayout==1?84:156;
      return (showResets?86:0)+(showCredits?64:0)+(ShortLayout==1?0:shortUnlimited?62:108)+116;
    }

    sealed class HeaderVisual:FrameworkElement {
      readonly OverlayWindow owner;
      int revision=-1,opacity,layout,source;
      string mode,language,indicator;
      ThemePalette palette;
      bool resets,credits,dot;

      internal HeaderVisual(OverlayWindow window) {
        owner=window;Height=30;Cursor=Cursors.Hand;Focusable=false;
        ContextMenu=window.optionsMenu;
        ContextMenuService.SetPlacement(this,System.Windows.Controls.Primitives.PlacementMode.Bottom);
        ContextMenuService.SetPlacementTarget(this,this);
        ContextMenuService.SetVerticalOffset(this,5);
        ContextMenuOpening+=delegate {owner.CloseHeaderDetails();};
        MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e) {
          owner.CloseHeaderDetails();
          if(owner.headerPlacement!="chat")owner.BeginSidebarPointer(sender,e);
        };
        MouseMove+=delegate(object sender,MouseEventArgs e) {
          if(owner.headerPlacement!="chat")owner.MoveSidebarPointer(sender,e);
        };
        MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e) {
          if(owner.headerPlacement!="chat"){owner.EndSidebarPointer(sender,e);return;}
          e.Handled=true;owner.ToggleHeaderMode();
        };
        LostMouseCapture+=delegate {
          if(owner.sidebarPointer&&owner.sidebarDragged)owner.sidebarSuppressClick=true;
          owner.sidebarPointer=false;owner.sidebarDragged=false;
        };
        IsVisibleChanged+=delegate {if(!IsVisible)owner.CloseHeaderDetails();};
      }

      internal void Refresh() {
        // This method also runs during interactive movement. Keep the existing
        // retained drawing until the underlying values or presentation change.
        bool showDot=owner.updateDot.Visibility==Visibility.Visible;
        if(revision==owner.receivedUpdates&&mode==owner.activeHeaderMode&&
           opacity==owner.sidebarBackgroundOpacity&&palette==owner.palette&&language==owner.language&&
           resets==owner.showResets&&credits==owner.showCredits&&layout==owner.ShortLayout&&
           source==owner.EffectiveContourIndex&&indicator==owner.fullProgressMode&&dot==showDot)return;
        revision=owner.receivedUpdates;mode=owner.activeHeaderMode;
        palette=owner.palette;language=owner.language;opacity=owner.sidebarBackgroundOpacity;
        resets=owner.showResets;credits=owner.showCredits;layout=owner.ShortLayout;
        source=owner.EffectiveContourIndex;indicator=owner.fullProgressMode;dot=showDot;
        Width=owner.HeaderPanelWidth(mode);
        AutomationProperties.SetName(this,owner.HeaderSummary());
        InvalidateVisual();
        if(owner.headerDetails!=null&&owner.headerDetails.IsOpen)
          owner.headerDetails.Child=owner.BuildHeaderDetails();
      }
      protected override void OnRender(DrawingContext dc) {
        owner.DrawHeader(dc,Width,mode);
      }
    }

    void RefreshHeaderPanel() {
      var host=Content as QuotaVisualHost;
      if(host==null)return;
      if(activeHeaderMode==null) {
        if(host.Child!=surface) {
          CloseHeaderDetails();
          optionsMenu.PlacementTarget=panel;
          optionsMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.Right;
          optionsMenu.HorizontalOffset=8;optionsMenu.VerticalOffset=0;
          host.Child=surface;
        }
        return;
      }
      if(headerVisual==null)headerVisual=new HeaderVisual(this);
      headerVisual.Refresh();
      if(host.Child!=headerVisual) {
        optionsMenu.PlacementTarget=headerVisual;
        optionsMenu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;
        optionsMenu.HorizontalOffset=0;optionsMenu.VerticalOffset=5;
        host.Child=headerVisual;
      }
    }

    string HeaderCreditBalance() {
      // The narrow vertical view uses an abbreviated balance. Six digits fit
      // here without abbreviating or rounding the user's available credits.
      string balance=creditsView==null?"":Get(creditsView,"balance");
      return balance.Length>0&&balance.Length<=7&&Get(creditsView,"unlimited")!="True"
        ?balance:creditsPanelBalance.Text;
    }

    void HeaderText(DrawingContext dc,string text,double x,double y,double maxWidth,double size,FontWeight weight,Brush color) {
      var type=new Typeface(FontFamily,FontStyles.Normal,weight,FontStretches.Normal);
      var run=new FormattedText(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,type,size,color,VisualTreeHelper.GetDpi(headerVisual).PixelsPerDip);
      if(run.Width>maxWidth)run.SetFontSize(size*maxWidth/run.Width);
      dc.DrawText(run,new Point(x-run.Width/2,y-run.Height/2));
    }

    void DrawHeader(DrawingContext dc,double width,string mode) {
      dc.DrawRoundedRectangle(panel.Background,new Pen(panel.BorderBrush,1),new Rect(.5,.5,width-1,29),8.5,8.5);
      bool stale=staleRowCount>0;
      if(stale)dc.PushOpacity(.55);
      if(fullProgressMode=="outline"||fullProgressMode=="both") {
        int selected=EffectiveContourIndex;
        var pen=new Pen(progressFills[selected].Background,2){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        dc.DrawGeometry(null,pen,ProgressGeometry.Create(width,30,IndicatorFraction(remainingQuota[selected])));
      }
      if(mode=="ultra")DrawUltraHeader(dc,width);
      else DrawHeaderCells(dc,mode=="compact");
      if(stale)dc.Pop();
      if(updateDot.Visibility==Visibility.Visible)
        dc.DrawEllipse(updateDot.Fill,null,new Point(7.5,7.5),1.85,1.85);
    }

    void DrawUltraHeader(DrawingContext dc,double width) {
      // As in the floating vertical pill, the bars are the quota readings.
      // Reserve a little extra space when the dot sits beside the upper bar.
      double x=(width-32)/2;
      if(ShortLayout==1) {
        DrawHeaderTrack(dc,1,x,13,32);
        return;
      }
      if(!shortUnlimited&&updateDot.Visibility==Visibility.Visible)x+=2;
      if(shortUnlimited)
        HeaderText(dc,values[0].Text,width/2,9,24,17,FontWeights.SemiBold,values[0].Foreground);
      else DrawHeaderTrack(dc,0,x,8,32);
      DrawHeaderTrack(dc,1,x,shortUnlimited?19:18,32);
    }

    void DrawHeaderCells(DrawingContext dc,bool compact) {
      double x=0;
      if(!compact&&showResets) {
        if(hasResetExpiry) {
          HeaderText(dc,resetsPanelCount.Text,26,15,32,14,FontWeights.SemiBold,resetsPanelCount.Foreground);
          HeaderText(dc,resetsPanelDate.Text,61,8.5,36,11,FontWeights.Normal,resetsPanelDate.Foreground);
          HeaderText(dc,resetsPanelTime.Text,61,20.5,36,11,FontWeights.SemiBold,resetsPanelTime.Foreground);
        }else {
          HeaderText(dc,T("headerResets"),43,8.5,60,10.5,FontWeights.Normal,Brush(palette.Secondary));
          HeaderText(dc,resetsPanelCount.Text,43,20.5,60,12,FontWeights.SemiBold,resetsPanelCount.Foreground);
        }
        x+=86;
      }
      if(!compact&&showCredits) {
        if(x>0)dc.DrawRectangle(divider.Background,null,new Rect(x,4,1,22));
        HeaderText(dc,creditsPanelLabel.Text,x+34,8.5,47,10.5,FontWeights.Normal,creditsPanelLabel.Foreground);
        HeaderText(dc,HeaderCreditBalance(),x+32,20.5,56,12,FontWeights.SemiBold,creditsPanelBalance.Foreground);
        x+=64;
      }
      if(x>0)dc.DrawRectangle(periods[0].Foreground,null,new Rect(x-1,4,2,22));
      for(int i=ShortLayout==1?1:0;i<2;i++) {
        if(i==1&&ShortLayout!=1)dc.DrawRectangle(divider.Background,null,new Rect(x,4,1,22));
        bool infinity=i==0&&shortUnlimited;
        double cell=compact?(ShortLayout==1?84:78):i==1?116:infinity?62:108;
        DrawHeaderQuota(dc,i,x,cell,compact,infinity);
        x+=cell;
      }
    }

    void DrawHeaderQuota(DrawingContext dc,int i,double x,double width,bool compact,bool infinity) {
      bool bars=fullProgressMode=="bars"||fullProgressMode=="both";
      double start=x+(x==0?12:7);
      double available=x+width-start-6;
      if(infinity) {
        HeaderText(dc,periods[i].Text,start+available*.23,15,available*.45,11,FontWeights.Normal,periods[i].Foreground);
        HeaderText(dc,values[i].Text,start+available*.74,14,available*.48,19,FontWeights.SemiBold,values[i].Foreground);
        return;
      }
      double timeX=x+width-(compact?22:24);
      double size=compact?13:14;
      double barWidth=compact?available-36:available-38;
      double labelWidth=compact?barWidth:i==0?20:27;
      double valueRight=compact?x+width-6:start+barWidth;
      double labelX=start+labelWidth/2,valueX=(start+labelWidth+valueRight)/2;
      double y=compact?8.5:bars?10.5:15;
      HeaderText(dc,periods[i].Text,labelX,y+.5,labelWidth,11,FontWeights.Normal,periods[i].Foreground);
      HeaderText(dc,values[i].Text,valueX,y,valueRight-start-labelWidth-2,size,FontWeights.SemiBold,values[i].Foreground);
      if(!compact)HeaderText(dc,dates[i].Text,timeX,8.5,36,11,FontWeights.Normal,Brush(palette.Date));
      HeaderText(dc,times[i].Text,timeX,20.5,34,11,FontWeights.SemiBold,times[i].Foreground);
      if(bars)DrawHeaderTrack(dc,i,start,19.5,barWidth);
    }

    void DrawHeaderTrack(DrawingContext dc,int i,double x,double y,double width) {
      dc.DrawRoundedRectangle(progressTracks[i].Background,null,new Rect(x,y,width,4),2,2);
      double fill=width*IndicatorFraction(remainingQuota[i]);
      if(fill>0)dc.DrawRoundedRectangle(progressFills[i].Background,null,new Rect(x,y,fill,4),2,2);
    }

    string ResetExpiryText() {
      if(hasResetExpiry)return resetsPanelDate.Text+"  "+resetsPanelTime.Text;
      var count=resetsView==null?"":Get(resetsView,"availableCount");
      return count==""||count=="0"?"":T("expiryMissing");
    }

    string HeaderSummary() {
      var parts=new List<string>();
      if(showResets)parts.Add(T("headerResets")+" "+resetsPanelCount.Text+" "+ResetExpiryText());
      if(showCredits)parts.Add(T("creditsLabel")+" "+HeaderCreditBalance());
      for(int i=ShortLayout==1?1:0;i<2;i++)parts.Add(periods[i].Text+" "+values[i].Text+(i==0&&shortUnlimited?"":" "+dates[i].Text+" "+times[i].Text));
      if(staleRowCount>0)parts.Add(T("resetsStale"));
      if(updateDot.Visibility==Visibility.Visible)parts.Add(T("headerUpdate"));
      return String.Join(", ",parts);
    }

    void HeaderDetailRow(StackPanel body,string label,string value,string when,Brush color) {
      var grid=new Grid {Height=31};
      var name=Text(label,13,FontWeights.Normal,palette.Secondary);
      name.HorizontalAlignment=HorizontalAlignment.Left;name.VerticalAlignment=VerticalAlignment.Center;
      var amount=Text(value,13,FontWeights.SemiBold,palette.MenuText);
      amount.Foreground=color;amount.HorizontalAlignment=HorizontalAlignment.Left;
      amount.VerticalAlignment=VerticalAlignment.Center;amount.Margin=new Thickness(85,0,0,0);
      var time=Text(when,13,FontWeights.Normal,palette.MenuText);
      time.HorizontalAlignment=HorizontalAlignment.Right;time.VerticalAlignment=VerticalAlignment.Center;
      grid.Children.Add(name);grid.Children.Add(amount);grid.Children.Add(time);body.Children.Add(grid);
    }

    Border BuildHeaderDetails() {
      var body=new StackPanel();
      if(showResets)HeaderDetailRow(body,T("headerResets"),resetsPanelCount.Text,ResetExpiryText(),resetsPanelCount.Foreground);
      if(showCredits)HeaderDetailRow(body,T("creditsLabel"),HeaderCreditBalance(),"",creditsPanelBalance.Foreground);
      if(showResets||showCredits)body.Children.Add(new Border {Background=Brush(palette.MenuDivider),Height=1});
      for(int i=ShortLayout==1?1:0;i<2;i++)
        HeaderDetailRow(body,i==0?periods[i].Text:T("weekly"),values[i].Text,i==0&&shortUnlimited?"":dates[i].Text+"  "+times[i].Text,values[i].Foreground);
      if(staleRowCount>0)body.Children.Add(new TextBlock {Text=T("resetsStale"),TextWrapping=TextWrapping.Wrap,Foreground=Brush(palette.Warning),Margin=new Thickness(0,5,0,4)});
      if(updateDot.Visibility==Visibility.Visible) {
        body.Children.Add(new Border {Background=Brush(palette.MenuDivider),Height=1});
        body.Children.Add(new TextBlock {Text="●  "+T("headerUpdate"),Foreground=Brush(palette.MenuCheck),Margin=new Thickness(0,7,0,3)});
      }
      return new Border {Width=266,Background=Brush(palette.MenuSurface),BorderThickness=new Thickness(1),BorderBrush=Brush(palette.MenuBorder),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,6,12,6),Child=body};
    }

    void ToggleHeaderDetails() {
      if(headerDetails!=null&&headerDetails.IsOpen){CloseHeaderDetails();return;}
      if(closing||activeHeaderMode==null||headerVisual==null||!headerVisual.IsVisible)return;
      if(headerDetails==null) {
        headerDetails=new System.Windows.Controls.Primitives.Popup {
          PlacementTarget=headerVisual,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom,
          VerticalOffset=5,AllowsTransparency=true,Focusable=false,StaysOpen=true
        };
        headerDetailsDismiss=new MenuDismissWatcher(Dispatcher,delegate{return headerDetails.IsOpen;},CloseHeaderDetails,null);
        headerDetails.Closed+=delegate {headerDetailsDismiss.Stop();};
        headerDetails.MouseDown+=delegate {CloseHeaderDetails();};
        Closed+=delegate {CloseHeaderDetails();headerDetailsDismiss.Dispose();};
      }
      headerDetails.Child=BuildHeaderDetails();
      headerDetails.HorizontalOffset=(headerVisual.Width-266)/2;
      headerDetails.IsOpen=true;
      headerDetailsDismiss.Start();
    }
    void CloseHeaderDetails() {
      if(headerDetails!=null&&headerDetails.IsOpen)headerDetails.IsOpen=false;
    }

  }
}
