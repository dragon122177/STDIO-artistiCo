using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace VCVH.Desktop;

internal sealed partial class DeckCaseStudioWindow
{
    public sealed record SharedFrontSettings(bool Enabled,bool HasImage,int Fit,double Zoom,double X,double Y);
    private const string SharedFrontFile="Shared_Front.png";
    private BitmapSource? _sharedFrontImage;
    private readonly CheckBox _sharedFront=new(){Content="Link Front + Lid front / Unir frente y tapa"};
    private readonly ComboBox _sharedFit=new();
    private readonly Slider _sharedZoom=Slider(.25,3,1),_sharedX=Slider(-1,1,0),_sharedY=Slider(-1,1,0);
    private readonly TextBlock _sharedInfo=new(){TextWrapping=TextWrapping.Wrap};
    private static SharedFrontSettings DefaultSharedFront()=>new(false,false,1,1,0,0);

    private bool IsLinkedFront(string name)=>_sharedFront.IsChecked==true&&(name is "Front" or "Lid front");

    private void AddSharedFrontControls(Panel settings)
    {
        var panel=new StackPanel();
        panel.Children.Add(_sharedFront);
        panel.Children.Add(new TextBlock{Text="One image across both panels. Independent images are retained when linked.",TextWrapping=TextWrapping.Wrap});
        var actions=new WrapPanel();
        AddButton(actions,"Load shared image / Cargar",LoadSharedImage);
        AddButton(actions,"Clear shared / Limpiar",()=>SetSharedImage(null));
        panel.Children.Add(actions);
        foreach(string mode in new[]{"Fit","Cover","Stretch"})_sharedFit.Items.Add(mode);
        _sharedFit.SelectedIndex=1;
        Field(panel,"Shared placement / Ajuste comun",_sharedFit);
        Field(panel,"Shared zoom / Zoom comun",_sharedZoom);
        Field(panel,"Shared horizontal offset / Desplazamiento X",_sharedX);
        Field(panel,"Shared vertical offset / Desplazamiento Y",_sharedY);
        panel.Children.Add(_sharedInfo);
        settings.Children.Add(new Expander{Header="Continuous front artwork / Imagen continua",Content=panel,IsExpanded=true});
        _sharedFront.Checked+=(_,_)=>SharedFrontChanged();
        _sharedFront.Unchecked+=(_,_)=>SharedFrontChanged();
        _sharedFit.SelectionChanged+=(_,_)=>QueuePreview();
        foreach(var slider in new[]{_sharedZoom,_sharedX,_sharedY})slider.ValueChanged+=(_,_)=>QueuePreview();
    }

    private void SharedFrontChanged()
    {
        if(_loading)return;
        SyncSharedFrontUi();Refresh();
    }

    private void SyncSharedFrontUi()
    {
        bool linked=_face.SelectedIndex>=0&&IsLinkedFront((string)_face.SelectedItem);
        _fit.IsEnabled=_zoom.IsEnabled=_x.IsEnabled=_y.IsEnabled=!linked;
        _sharedInfo.Text=(_sharedFrontImage is null?"No shared image loaded / Sin imagen compartida.":"Shared image loaded / Imagen compartida cargada.")+
            (linked?"\nUse the shared placement controls for both panels. Load/Clear image acts on the shared image.":"");
    }

    private void LoadSharedImage()
    {
        var dialog=new OpenFileDialog{Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp"};
        if(dialog.ShowDialog(this)!=true)return;
        SetSharedImage(ReadImage(dialog.FileName));
        _sharedFront.IsChecked=true;
        SyncSharedFrontUi();Refresh();
    }

    private void SetSharedImage(BitmapSource? image)
    {
        CheckImageBudget(_faces.Values.Select(f=>f.Image).Append(image));
        _sharedFrontImage=image;
        SyncSharedFrontUi();Refresh();
    }

    private void ClearCurrentImage()
    {
        if(IsLinkedFront((string)_face.SelectedItem))SetSharedImage(null);
        else{Current.Image=null;Refresh();}
    }

    private SharedFrontSettings CaptureSharedFront()=>new(_sharedFront.IsChecked==true,_sharedFrontImage!=null,
        Math.Max(0,_sharedFit.SelectedIndex),_sharedZoom.Value,_sharedX.Value,_sharedY.Value);

    private void ValidateSharedFront(SharedFrontSettings s)
    {
        if(s.Fit is <0 or >2)throw new InvalidDataException("Invalid shared front fit mode.");
        Bounded(s.Zoom,_sharedZoom);Bounded(s.X,_sharedX);Bounded(s.Y,_sharedY);
    }

    private void ApplySharedFront(SharedFrontSettings s,BitmapSource? image)
    {
        _sharedFrontImage=image;_sharedFront.IsChecked=s.Enabled;_sharedFit.SelectedIndex=s.Fit;
        _sharedZoom.Value=s.Zoom;_sharedX.Value=s.X;_sharedY.Value=s.Y;
    }

    // Match Shell's straight artwork panels: rounded cap shoulders are not
    // textured, and the small hinge gap is not part of the artwork canvas.
    private (double Width,double Lid,double Body) SharedPanelDimensions()
    {
        double w=_width.Value,h=_height.Value,d=_depth.Value;
        double radius=Math.Min(.078,Math.Min(w,d)*.095),roll=Math.Min(.052,Math.Min(w,d)*.060);
        return (w-2*radius,h*_lid.Value-roll,h*(1-_lid.Value)-roll);
    }

    private void DrawSharedFront(DrawingContext dc,string name,Rect rect)
    {
        if(_sharedFrontImage is not { } image)return;
        var (width,lid,body)=SharedPanelDimensions();
        double total=lid+body;
        double sx=width/image.PixelWidth,sy=total/image.PixelHeight;
        var s=CaptureSharedFront();
        double scale=s.Fit==1?Math.Max(sx,sy):Math.Min(sx,sy);
        double iw=(s.Fit==2?width:image.PixelWidth*scale)*s.Zoom;
        double ih=(s.Fit==2?total:image.PixelHeight*scale)*s.Zoom;
        double x=(width-iw)/2+s.X*width/2,y=(total-ih)/2+s.Y*total/2;
        double panelHeight=name=="Lid front"?lid:body,offset=name=="Lid front"?0:lid;
        // Both crops evaluate exactly the same placed image in global physical
        // coordinates. The existing per-face clip cuts at the seam.
        dc.DrawImage(image,new Rect(x*rect.Width/width,(y-offset)*rect.Height/panelHeight,
            iw*rect.Width/width,ih*rect.Height/panelHeight));
    }

    private void VerifySharedFront()
    {
        var saved=CaptureSharedFront();var old=_sharedFrontImage;
        var frontImage=_faces["Front"].Image;var lidImage=_faces["Lid front"].Image;
        try
        {
            // Top half red, bottom half blue. Independent art must be preserved.
            var shared=BitmapSource.Create(1,2,96,96,PixelFormats.Bgra32,null,
                new byte[]{0,0,255,255,255,0,0,255},4);
            var independent=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,255,0,255},4);
            _faces["Front"].Image=independent;_faces["Lid front"].Image=independent;
            _loading=true;ApplySharedFront(new SharedFrontSettings(true,true,2,1,0,0),shared);_loading=false;
            static Color Sample(BitmapSource bmp,double y)
            {
                var pixel=new byte[4];
                bmp.CopyPixels(new Int32Rect(bmp.PixelWidth/2,(int)(bmp.PixelHeight*y),1,1),pixel,4,0);
                return Color.FromRgb(pixel[2],pixel[1],pixel[0]);
            }
            var lid=RasterSurface("Lid front",256);var body=RasterSurface("Front",256);
            var top=Sample(lid,.15);var bottom=Sample(body,.85);
            if(top.R<=top.B||bottom.B<=bottom.R)throw new InvalidDataException("Shared front artwork crops are reversed or missing.");
            // At the actual join both surfaces sample adjacent points on the same image.
            var edge1=Sample(lid,.96);var edge2=Sample(body,.02);
            if(Math.Abs(edge1.R-edge2.R)>70||Math.Abs(edge1.B-edge2.B)>70)
                throw new InvalidDataException("Shared front artwork is discontinuous at the seam.");
            _loading=true;ApplySharedFront(CaptureSharedFront() with { Enabled=false },shared);_loading=false;
            if(Sample(RasterSurface("Front",256),.5).G<200||Sample(RasterSurface("Lid front",256),.5).G<200)
                throw new InvalidDataException("Independent artwork was not restored.");
        }
        finally
        {
            _loading=true;
            _faces["Front"].Image=frontImage;_faces["Lid front"].Image=lidImage;
            ApplySharedFront(saved,old);_loading=false;SyncSharedFrontUi();
        }
    }
}
