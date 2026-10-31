using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Media.Imaging;
using LuckyCharm.Physics;

using WpfBrush = System.Windows.Media.Brush;
using WpfColor = System.Windows.Media.Color;
using WpfImageBrush = System.Windows.Media.ImageBrush;
using WpfLinearGradientBrush = System.Windows.Media.LinearGradientBrush;
using WpfGradientStop = System.Windows.Media.GradientStop;
using WpfSolidColorBrush = System.Windows.Media.SolidColorBrush;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace LuckyCharm.Rendering;

/// <summary>
/// Renders the Hamsa on a genuinely flexible, pinned lanyard.
/// The physics anchor never moves with the window or cursor.
/// </summary>
public sealed class LanyardRenderer
{
    private readonly Viewport3D _viewport;
    private readonly Model3DGroup _scene = new();
    private readonly ModelVisual3D _visual;
    private readonly List<GeometryModel3D> _ropeSegments = [];
    private readonly Model3DGroup _charmGroup = new();
    private readonly LanyardSimulation _simulation;
    private readonly PerspectiveCamera _camera;
    private readonly GeometryModel3D _charmFront;
    private readonly GeometryModel3D _charmBack;

    private Material _ropeMaterial;
    private double _swayAngle;

    private const double CharmWidth = 0.90;
    private const double CharmHeight = 1.56;
    private const double CharmDepth = 0.035;
    private const double RopeRadius = 0.018;
    private const double WorldScale = 1.55;

    private string DefaultCharmPath =>
        Path.Combine(AppContext.BaseDirectory, "Assets", "chilli.png");

    public LanyardRenderer(
        Viewport3D viewport,
        LanyardSimulation simulation)
    {
        _viewport = viewport;
        _simulation = simulation;

        _camera = new PerspectiveCamera
        {
            Position = new Point3D(0, 0.15, 7.4),
            LookDirection = new Vector3D(0, 0, -7.4),
            UpDirection = new Vector3D(0, 1, 0),
            FieldOfView = 40
        };

        _viewport.Camera = _camera;

        _scene.Children.Add(
            new AmbientLight(
                WpfColor.FromRgb(125, 125, 130)));

        _scene.Children.Add(
            new DirectionalLight(
                Colors.White,
                new Vector3D(-0.35, -0.75, -1.0)));

        _scene.Children.Add(
            new DirectionalLight(
                WpfColor.FromRgb(190, 205, 235),
                new Vector3D(0.65, 0.25, -0.8)));

        _ropeMaterial =
            new DiffuseMaterial(CreateRopeBrush());

        var defaultMaterial =
            CreateImageMaterial(
                DefaultCharmPath,
                CreateFallbackBrush());

        _charmFront = new GeometryModel3D
        {
            Geometry = CreateTexturedPlane(
                CharmWidth,
                CharmHeight,
                CharmDepth / 2,
                true),

            Material = defaultMaterial,
            BackMaterial = defaultMaterial
        };

        _charmBack = new GeometryModel3D
        {
            Geometry = CreateTexturedPlane(
                CharmWidth,
                CharmHeight,
                -CharmDepth / 2,
                false),

            Material = defaultMaterial,
            BackMaterial = defaultMaterial
        };

        _charmGroup.Children.Add(_charmFront);
        _charmGroup.Children.Add(_charmBack);

        _visual = new ModelVisual3D
        {
            Content = _scene
        };

        _viewport.Children.Add(_visual);

        for (var i = 0;
             i < _simulation.Nodes.Count - 1;
             i++)
        {
            var segment = new GeometryModel3D
            {
                Material = _ropeMaterial,
                BackMaterial = _ropeMaterial
            };

            _ropeSegments.Add(segment);
            _scene.Children.Add(segment);
        }

        _scene.Children.Add(_charmGroup);
    }

    public void ToggleFlip()
    {
        // Deliberately disabled.
        // The charm must never flip automatically.
        // The Hamsa always faces the user.
    }

    public void SetFrontImage(string? path)
    {
        var actual =
            string.IsNullOrWhiteSpace(path)
                ? DefaultCharmPath
                : path;

        var material =
            CreateImageMaterial(
                actual,
                CreateFallbackBrush());

        _charmFront.Material = material;
        _charmFront.BackMaterial = material;
    }

    public void SetBackImage(string? path)
    {
        var actual =
            string.IsNullOrWhiteSpace(path)
                ? DefaultCharmPath
                : path;

        var material =
            CreateImageMaterial(
                actual,
                CreateFallbackBrush());

        _charmBack.Material = material;
        _charmBack.BackMaterial = material;
    }

    public void SetCardColor(WpfColor color)
    {
        // Kept for settings compatibility.
        // The Hamsa is artwork rather than a card.
    }

    public void SetStrapColor(WpfColor color)
    {

        _ropeMaterial = new DiffuseMaterial(CreateRopeBrush());

        foreach (var segment in _ropeSegments)
        {
            segment.Material = _ropeMaterial;
            segment.BackMaterial = _ropeMaterial;
        }
    }

    public void Render(double dt)
    {
        for (var i = 0;
             i < _ropeSegments.Count;
             i++)
        {
            var a =
                ToPoint(
                    _simulation.Nodes[i].Position);

            var b =
                ToPoint(
                    _simulation.Nodes[i + 1].Position);

            _ropeSegments[i].Geometry =
                CreateCylinderBetween(
                    a,
                    b,
                    RopeRadius,
                    8);
        }

        var tail =
            _simulation.Nodes[^1].Position;

        var previous =
            _simulation.Nodes[^2].Position;

        var ropeVector =
            tail - previous;

        // Keep the charm's visual rotation subtle.
        // This prevents sudden 180-degree flipping.
        var screenAngle =
            Math.Atan2(
                ropeVector.X,
                -ropeVector.Y)
            * 180.0
            / Math.PI;

        var rollTarget =
            Math.Clamp(
                screenAngle * 0.55,
                -18.0,
                18.0);

        _swayAngle +=
            (rollTarget - _swayAngle)
            * Math.Min(
                1.0,
                dt * 10.0);

        var tailPoint =
            ToPoint(tail);

        // The rope tail is the actual attachment point at the top of the
        // artwork. The charm plane itself is not WorldScale-scaled, so use
        // its real half-height here. This makes the rope meet the charm
        // instead of floating above it.
        var charmCenter =
            new Point3D(
                tailPoint.X,
                tailPoint.Y - (CharmHeight * 0.5),
                tailPoint.Z);

        var transform =
            new Transform3DGroup();

        transform.Children.Add(
            new RotateTransform3D(
                new AxisAngleRotation3D(
                    new Vector3D(0, 0, 1),
                    _swayAngle)));

        transform.Children.Add(
            new TranslateTransform3D(
                charmCenter.X,
                charmCenter.Y,
                charmCenter.Z));

        _charmGroup.Transform = transform;
    }

    public Vec3 GetTailPosition() =>
        _simulation.Nodes[^1].Position;

    public System.Windows.Point WorldToPhysics(
        WpfPoint pixelPoint,
        WpfSize viewportSize)
    {
        // Approximate the perspective camera's z=0 projection.
        // The interaction window remains fixed, so cursor
        // movement affects physics rather than moving the window.

        var aspect =
            Math.Max(
                viewportSize.Width /
                Math.Max(
                    viewportSize.Height,
                    1.0),
                0.1);

        var vertical =
            2.0 *
            7.4 *
            Math.Tan(
                _camera.FieldOfView *
                Math.PI /
                360.0);

        var horizontal =
            vertical * aspect;

        var x =
            (pixelPoint.X /
             Math.Max(
                 viewportSize.Width,
                 1.0)
             - 0.5)
            * horizontal;

        var y =
            (0.5 -
             pixelPoint.Y /
             Math.Max(
                 viewportSize.Height,
                 1.0))
            * vertical;

        return new System.Windows.Point(
            x,
            y);
    }

    public Vec3 PixelDeltaToPhysics(
        System.Windows.Vector delta,
        WpfSize viewportSize)
    {
        var aspect =
            Math.Max(
                viewportSize.Width /
                Math.Max(
                    viewportSize.Height,
                    1.0),
                0.1);

        var vertical =
            2.0 *
            7.4 *
            Math.Tan(
                _camera.FieldOfView *
                Math.PI /
                360.0);

        var horizontal =
            vertical * aspect;

        return new Vec3(
            delta.X /
            Math.Max(
                viewportSize.Width,
                1.0)
            * horizontal,

            -delta.Y /
            Math.Max(
                viewportSize.Height,
                1.0)
            * vertical,

            0);
    }

    private Point3D ToPoint(Vec3 p) =>
        new(
            p.X * WorldScale,
            p.Y * WorldScale,
            p.Z * WorldScale);

    private static Material CreateImageMaterial(
        string path,
        WpfBrush fallback)
    {
        if (string.IsNullOrWhiteSpace(path) ||
            !File.Exists(path))
        {
            return new DiffuseMaterial(fallback);
        }

        try
        {
            var bitmap =
                new BitmapImage();

            bitmap.BeginInit();

            bitmap.UriSource =
                new Uri(
                    path,
                    UriKind.Absolute);

            bitmap.CacheOption =
                BitmapCacheOption.OnLoad;

            bitmap.CreateOptions =
                BitmapCreateOptions
                    .PreservePixelFormat;

            bitmap.EndInit();
            bitmap.Freeze();

            var brush =
                new WpfImageBrush(bitmap)
                {
                    Stretch = Stretch.Fill,
                    AlignmentX =
                        AlignmentX.Center,
                    AlignmentY =
                        AlignmentY.Center
                };

            brush.Freeze();

            return new DiffuseMaterial(brush);
        }
        catch
        {
            return new DiffuseMaterial(fallback);
        }
    }

    private static WpfBrush CreateRopeBrush()
    {
        var brush =
            new WpfLinearGradientBrush
            {
                StartPoint =
                    new WpfPoint(0, 0),

                EndPoint =
                    new WpfPoint(1, 0)
            };

        brush.GradientStops.Add(
            new WpfGradientStop(
                WpfColor.FromRgb(120, 75, 15),
                0));

        brush.GradientStops.Add(
            new WpfGradientStop(
                WpfColor.FromRgb(255, 190, 55),
                0.45));

        brush.GradientStops.Add(
            new WpfGradientStop(
                WpfColor.FromRgb(140, 85, 18),
                1));

        brush.Freeze();

        return brush;
    }

    private static WpfBrush CreateFallbackBrush()
    {
        var brush =
            new WpfSolidColorBrush(
                WpfColor.FromRgb(
                    218,
                    165,
                    32));

        brush.Freeze();

        return brush;
    }

    private static MeshGeometry3D CreateTexturedPlane(
        double width,
        double height,
        double z,
        bool front)
    {
        var mesh =
            new MeshGeometry3D();

        mesh.Positions.Add(
            new Point3D(
                -width / 2,
                height / 2,
                z));

        mesh.Positions.Add(
            new Point3D(
                width / 2,
                height / 2,
                z));

        mesh.Positions.Add(
            new Point3D(
                width / 2,
                -height / 2,
                z));

        mesh.Positions.Add(
            new Point3D(
                -width / 2,
                -height / 2,
                z));

        if (front)
        {
            mesh.TextureCoordinates.Add(
                new WpfPoint(0, 0));

            mesh.TextureCoordinates.Add(
                new WpfPoint(1, 0));

            mesh.TextureCoordinates.Add(
                new WpfPoint(1, 1));

            mesh.TextureCoordinates.Add(
                new WpfPoint(0, 1));

            mesh.TriangleIndices.Add(0);
            mesh.TriangleIndices.Add(1);
            mesh.TriangleIndices.Add(2);

            mesh.TriangleIndices.Add(0);
            mesh.TriangleIndices.Add(2);
            mesh.TriangleIndices.Add(3);
        }
        else
        {
            mesh.TextureCoordinates.Add(
                new WpfPoint(1, 0));

            mesh.TextureCoordinates.Add(
                new WpfPoint(0, 0));

            mesh.TextureCoordinates.Add(
                new WpfPoint(0, 1));

            mesh.TextureCoordinates.Add(
                new WpfPoint(1, 1));

            mesh.TriangleIndices.Add(0);
            mesh.TriangleIndices.Add(2);
            mesh.TriangleIndices.Add(1);

            mesh.TriangleIndices.Add(0);
            mesh.TriangleIndices.Add(3);
            mesh.TriangleIndices.Add(2);
        }

        return mesh;
    }

    private static MeshGeometry3D CreateCylinderBetween(
        Point3D a,
        Point3D b,
        double radius,
        int sides)
    {
        var axis = b - a;

        var length = axis.Length;

        if (length < 0.00001)
        {
            return CreateCylinderBetween(
                a,
                a + new Vector3D(
                    0,
                    0.001,
                    0),
                radius,
                sides);
        }

        axis.Normalize();

        var helper =
            Math.Abs(
                Vector3D.DotProduct(
                    axis,
                    new Vector3D(
                        0,
                        1,
                        0)))
            > 0.9

            ? new Vector3D(
                1,
                0,
                0)

            : new Vector3D(
                0,
                1,
                0);

        var u =
            Vector3D.CrossProduct(
                axis,
                helper);

        u.Normalize();

        var v =
            Vector3D.CrossProduct(
                axis,
                u);

        v.Normalize();

        var mesh =
            new MeshGeometry3D();

        for (var i = 0;
             i < sides;
             i++)
        {
            var angle =
                2 *
                Math.PI *
                i /
                sides;

            var offset =
                u *
                (Math.Cos(angle) *
                 radius)
                +
                v *
                (Math.Sin(angle) *
                 radius);

            mesh.Positions.Add(
                a + offset);

            mesh.Positions.Add(
                b + offset);
        }

        var bottomCenter =
            mesh.Positions.Count;

        mesh.Positions.Add(a);

        var topCenter =
            mesh.Positions.Count;

        mesh.Positions.Add(b);

        for (var i = 0;
             i < sides;
             i++)
        {
            var next =
                (i + 1) % sides;

            var a0 =
                i * 2;

            var b0 =
                i * 2 + 1;

            var a1 =
                next * 2;

            var b1 =
                next * 2 + 1;

            mesh.TriangleIndices.Add(a0);
            mesh.TriangleIndices.Add(a1);
            mesh.TriangleIndices.Add(b1);

            mesh.TriangleIndices.Add(a0);
            mesh.TriangleIndices.Add(b1);
            mesh.TriangleIndices.Add(b0);

            mesh.TriangleIndices.Add(
                bottomCenter);

            mesh.TriangleIndices.Add(a1);
            mesh.TriangleIndices.Add(a0);

            mesh.TriangleIndices.Add(
                topCenter);

            mesh.TriangleIndices.Add(b0);
            mesh.TriangleIndices.Add(b1);
        }

        return mesh;
    }
}