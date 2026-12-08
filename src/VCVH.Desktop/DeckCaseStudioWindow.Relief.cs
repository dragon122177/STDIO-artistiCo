using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace VCVH.Desktop;

internal sealed partial class DeckCaseStudioWindow
{
    public sealed record ReliefSettings(bool Enabled, bool Letters, bool Triangle, bool UseTexture,
        string Color, double Depth, int Finish);

    private readonly CheckBox _reliefEnabled=new(){Content="Enable 3D emblem / Activar relieve",IsChecked=true},
        _reliefLetters=new(){Content="DUELIST CARD CASE",IsChecked=true},
        _reliefTriangle=new(){Content="Triangle / Triangulo",IsChecked=true},
        _reliefTexture=new(){Content="Inherit lid texture (no paint) / Heredar textura",IsChecked=false};
    private readonly TextBox _reliefColor=new(){Text="#D5D9DE",MaxLength=7};
    private readonly Slider _reliefDepth=Slider(.002,.045,.018);
    private readonly ComboBox _reliefFinish=new();
    private string _lastReliefColor="#D5D9DE";

    private static ReliefSettings DefaultRelief()=>new(true,true,true,false,"#D5D9DE",.018,3);

    private void AddReliefControls(Panel settings)
    {
        var panel=new StackPanel();
        panel.Children.Add(_reliefEnabled);
        panel.Children.Add(_reliefLetters);
        panel.Children.Add(_reliefTriangle);
        panel.Children.Add(_reliefTexture);
        Field(panel,"Emblem paint (#RRGGBB) / Color",_reliefColor);
        Field(panel,"Extrusion depth / Profundidad",_reliefDepth);
        foreach(var finish in Finishes)_reliefFinish.Items.Add(finish.Name);
        _reliefFinish.SelectedIndex=DefaultRelief().Finish;
        Field(panel,"Emblem material / Material del relieve",_reliefFinish);
        panel.Children.Add(new TextBlock{Text="Independent raised geometry on the front lid. Texture mode keeps your underlying image; flat surface PNGs omit the emblem.",TextWrapping=TextWrapping.Wrap});
        settings.Children.Add(new Expander{Header="3D emblem / Relieve 3D",Content=panel,IsExpanded=true});
        foreach(var box in new[]{_reliefEnabled,_reliefLetters,_reliefTriangle,_reliefTexture})
        {
            box.Checked+=(_,_)=>ReliefChanged();
            box.Unchecked+=(_,_)=>ReliefChanged();
        }
        _reliefColor.TextChanged+=(_,_)=>ReliefChanged();
        _reliefDepth.ValueChanged+=(_,_)=>QueuePreview();
        _reliefFinish.SelectionChanged+=(_,_)=>QueuePreview();
    }

    private void ReliefChanged()
    {
        if(ValidColor(_reliefColor.Text))_lastReliefColor=_reliefColor.Text;
        _reliefColor.IsEnabled=_reliefTexture.IsChecked!=true;
        QueuePreview();
    }

    private ReliefSettings CaptureRelief()=>new(_reliefEnabled.IsChecked==true,_reliefLetters.IsChecked==true,
        _reliefTriangle.IsChecked==true,_reliefTexture.IsChecked==true,_lastReliefColor,_reliefDepth.Value,
        Math.Max(0,_reliefFinish.SelectedIndex));

    private void ValidateRelief(ReliefSettings r)
    {
        if(r.Color is null||!ValidColor(r.Color)||r.Finish<0||r.Finish>=Finishes.Length)
            throw new InvalidDataException("Invalid emblem settings.");
        Bounded(r.Depth,_reliefDepth);
    }

    private void ApplyRelief(ReliefSettings r)
    {
        _lastReliefColor=r.Color;
        _reliefEnabled.IsChecked=r.Enabled;_reliefLetters.IsChecked=r.Letters;
        _reliefTriangle.IsChecked=r.Triangle;_reliefTexture.IsChecked=r.UseTexture;
        _reliefColor.Text=r.Color;_reliefColor.IsEnabled=!r.UseTexture;
        _reliefDepth.Value=r.Depth;_reliefFinish.SelectedIndex=r.Finish;
    }

    // The lettering is an outlined vector approximation, not a recovered game logo.
    // Independent line fitting keeps the first line narrower, as in the reference.
    private static Geometry FitEmblem(Geometry g,Rect target)
    {
        g=g.Clone();
        var b=g.Bounds;
        // Targets are normalized to the physical lid panel; independent axis scaling
        // compensates for its non-square aspect ratio and keeps the lettering compact.
        double sx=target.Width/b.Width,sy=target.Height/b.Height;
        var m=new Matrix(sx,0,0,sy,target.X-b.X*sx,target.Y-b.Y*sy);
        g.Transform=new MatrixTransform(m);return g;
    }

    private static Geometry EmblemLine(string text,Rect target)
    {
        var ft=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Arial Black"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),
            100,Brushes.White,1);
        return FitEmblem(ft.BuildGeometry(new Point(0,0)).Clone(),target);
    }

    private static Geometry EmblemTriangle()=>FitEmblem(
        Geometry.Parse("M 0,0 L 100,0 50,35 Z M 22,6 L 50,24 78,6 Z"),new Rect(.40,.61,.20,.15));

    private static List<(Point A,Point B)> OutlineEdges(Geometry geometry)
    {
        var path=geometry.GetOutlinedPathGeometry(.00015,ToleranceType.Absolute)
            .GetFlattenedPathGeometry(.00015,ToleranceType.Absolute);
        var edges=new List<(Point,Point)>();
        foreach(var f in path.Figures)
        {
            if(!f.IsFilled)continue;
            var p=f.StartPoint;
            void Add(Point q){if((q-p).LengthSquared>1e-16)edges.Add((p,q));p=q;}
            foreach(var segment in f.Segments)
            {
                if(segment is PolyLineSegment poly)foreach(var q in poly.Points)Add(q);
                else if(segment is LineSegment line)Add(line.Point);
            }
            Add(f.StartPoint);
        }
        return edges;
    }

    // Tessellate the actual outlined glyphs by horizontal slabs. Pairing
    // crossings preserves letter counters (D, A, R, etc.) and the triangle hole.
    private static MeshGeometry3D ReliefFaceMesh(List<(Point A,Point B)> edges,Func<Point,double,Point3D> at,double depth)
    {
        var mesh=new MeshGeometry3D();
        var levels=edges.SelectMany(e=>new[]{e.A.Y,e.B.Y}).Distinct().OrderBy(y=>y).ToArray();
        static double XAt((Point A,Point B) e,double y)=>e.A.X+(e.B.X-e.A.X)*(y-e.A.Y)/(e.B.Y-e.A.Y);
        for(int k=0;k+1<levels.Length;k++)
        {
            double y0=levels[k],y1=levels[k+1],mid=(y0+y1)/2;
            if(y1-y0<1e-10)continue;
            var active=edges.Where(e=>mid>Math.Min(e.A.Y,e.B.Y)&&mid<Math.Max(e.A.Y,e.B.Y))
                .OrderBy(e=>XAt(e,mid)).ToArray();
            for(int i=0;i+1<active.Length;i+=2)
            {
                var l=active[i];var r=active[i+1];
                var uv=new[]{new Point(XAt(l,y0),y0),new Point(XAt(l,y1),y1),
                    new Point(XAt(r,y1),y1),new Point(XAt(r,y0),y0)};
                AddReliefQuad(mesh,uv.Select(p=>at(p,depth)).ToArray(),uv);
            }
        }
        mesh.Freeze();return mesh;
    }

    private static void AddReliefQuad(MeshGeometry3D mesh,Point3D[] points,Point[] uv)
    {
        int start=mesh.Positions.Count;
        foreach(var p in points)mesh.Positions.Add(p);
        foreach(var p in uv)mesh.TextureCoordinates.Add(p);
        foreach(int i in new[]{0,1,2,0,2,3})mesh.TriangleIndices.Add(start+i);
    }

    private static Material TextureSide(Drawing drawing,double shade)
    {
        var group=new DrawingGroup();
        using(var dc=group.Open())
        {
            dc.DrawDrawing(drawing);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(shade*255),0,0,0)),null,drawing.Bounds);
        }
        group.Freeze();return SurfaceMaterial(group);
    }

    private void AddLidRelief(Model3DGroup lid,double w,double d,double low,double high,LightingSettings lighting,bool lit)
    {
        var r=CaptureRelief();
        if(!r.Enabled||(!r.Letters&&!r.Triangle))return;
        double radius=Math.Min(.078,Math.Min(w,d)*.095),roll=Math.Min(.052,Math.Min(w,d)*.060);
        double panelW=w-2*radius,panelH=high-low-roll;
        Point3D At(Point p,double depth)=>P(-panelW/2+p.X*panelW,high-roll-p.Y*panelH,d/2+depth);
        var drawing=Surface("Lid front");
        var front=Finished(r.UseTexture?SurfaceMaterial(drawing):Tone(r.Color,1),Finishes[r.Finish],lighting,lit);
        var side=Finished(r.UseTexture?TextureSide(drawing,.30):Tone(r.Color,.60),Finishes[r.Finish],lighting,lit);
        var edge=Finished(r.UseTexture?TextureSide(drawing,.12):Tone(r.Color,.82),Finishes[r.Finish],lighting,lit);
        var emblem=new Model3DGroup();
        var shapes=new List<Geometry>();
        if(r.Letters)
        {
            shapes.Add(EmblemLine("DUELIST",new Rect(.18,.23,.64,.19)));
            shapes.Add(EmblemLine("CARD CASE",new Rect(.10,.41,.80,.19)));
        }
        if(r.Triangle)shapes.Add(EmblemTriangle());
        foreach(var shape in shapes)
        {
            var edges=OutlineEdges(shape);
            if(edges.Count==0)continue;
            var face=ReliefFaceMesh(edges,At,r.Depth);
            if(face.TriangleIndices.Count>0)emblem.Children.Add(new GeometryModel3D(face,front){BackMaterial=front});
            var walls=new MeshGeometry3D();var highlights=new MeshGeometry3D();
            foreach(var (a,b) in edges)
            {
                var direction=b-a;
                var left=new Vector(-direction.Y,direction.X);left.Normalize();
                var mid=a+direction*.5;
                bool filledLeft=shape.FillContains(mid+left*.0002);
                // Reverse as necessary so wall normals face out of the glyph.
                var p=filledLeft?b:a;var q=filledLeft?a:b;
                var wall=left.Y<0?highlights:walls;
                AddReliefQuad(wall,new[]{At(p,0),At(q,0),At(q,r.Depth),At(p,r.Depth)},new[]{p,q,q,p});
            }
            foreach(var (mesh,material) in new[]{(walls,side),(highlights,edge)})
            {
                if(mesh.TriangleIndices.Count==0)continue;
                mesh.Freeze();emblem.Children.Add(new GeometryModel3D(mesh,material){BackMaterial=material});
            }
        }
        // This child is under the lid transform, so it follows the hinge in Open.
        lid.Children.Add(emblem);
    }

    private void VerifyRelief(byte[] flat)
    {
        var saved=CaptureRelief();
        try
        {
            _loading=true;ApplyRelief(DefaultRelief());_loading=false;
            var raised=Render("Normal",256,false);
            var pixels=new byte[flat.Length];raised.CopyPixels(pixels,1024,0);
            if(flat.SequenceEqual(pixels))throw new InvalidDataException("Raised emblem did not affect rendered pixels.");
            var view=new Viewport3D();Scene(view,"Open",false);
            var root=(Model3DGroup)((ModelVisual3D)view.Children[0]).Content;
            var lid=root.Children.OfType<Model3DGroup>().Last();
            if(lid.Transform is not RotateTransform3D||lid.Children.Last() is not Model3DGroup emblem||
                !emblem.Children.OfType<GeometryModel3D>().Any(g=>g.Geometry is MeshGeometry3D m&&m.Positions.Count>0))
                throw new InvalidDataException("Raised emblem is not attached to the hinged lid.");
            _loading=true;ApplyRelief(DefaultRelief() with { UseTexture=true,Letters=false });_loading=false;
            var inherited=Render("Normal",256,false);inherited.CopyPixels(pixels,1024,0);
            if(flat.SequenceEqual(pixels))throw new InvalidDataException("Texture-inherited triangle is not visible.");
        }
        finally{_loading=true;ApplyRelief(saved);_loading=false;}
    }
}
