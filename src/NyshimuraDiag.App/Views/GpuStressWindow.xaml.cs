using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Microsoft.Extensions.DependencyInjection;
using NyshimuraDiag.Core.Services;

namespace NyshimuraDiag.App.Views;

public partial class GpuStressWindow : Window
{
    private readonly HardwareMonitorService _monitor;
    private readonly AxisAngleRotation3D _rotX = new(new Vector3D(1, 0, 0), 0);
    private readonly AxisAngleRotation3D _rotY = new(new Vector3D(0, 1, 0), 0);
    private readonly Stopwatch _fpsWatch = Stopwatch.StartNew();
    private int _frames;
    private float _thermalCutoffC;
    public float PeakGpuTempC { get; private set; }
    public bool StoppedByThermalSafety { get; private set; }

    public GpuStressWindow(float thermalCutoffC = 92f)
    {
        InitializeComponent();
        _thermalCutoffC = thermalCutoffC;
        _monitor = App.Services.GetRequiredService<HardwareMonitorService>();

        BuildHeavyTorusMesh();
        CompositionTarget.Rendering += OnRenderFrame;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Closed += (_, _) => CompositionTarget.Rendering -= OnRenderFrame;
    }

    private void BuildHeavyTorusMesh()
    {
        // High-polygon torus knot mesh (heavy vertex + specular shading load on GPU)
        var mesh = new MeshGeometry3D();
        const int uSteps = 180;
        const int vSteps = 48;
        const double R = 1.9, r = 0.62;

        for (int i = 0; i <= uSteps; i++)
        {
            double u = 2 * Math.PI * i / uSteps;
            for (int j = 0; j <= vSteps; j++)
            {
                double v = 2 * Math.PI * j / vSteps;
                double x = (R + r * Math.Cos(v)) * Math.Cos(u);
                double y = (R + r * Math.Cos(v)) * Math.Sin(u);
                double z = r * Math.Sin(v) + 0.35 * Math.Sin(3 * u);
                mesh.Positions.Add(new Point3D(x, y, z));
                mesh.Normals.Add(new Vector3D(Math.Cos(v) * Math.Cos(u), Math.Cos(v) * Math.Sin(u), Math.Sin(v)));
            }
        }

        int stride = vSteps + 1;
        for (int i = 0; i < uSteps; i++)
        {
            for (int j = 0; j < vSteps; j++)
            {
                int a = i * stride + j;
                int b = (i + 1) * stride + j;
                int c = (i + 1) * stride + (j + 1);
                int d = i * stride + (j + 1);
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(c);
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(c); mesh.TriangleIndices.Add(d);
            }
        }

        var matGroup = new MaterialGroup();
        matGroup.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(56, 189, 248))));
        matGroup.Children.Add(new SpecularMaterial(Brushes.White, 90));

        var group = new Model3DGroup();
        for (int layer = 0; layer < 4; layer++)
        {
            var geom = new GeometryModel3D(mesh, matGroup) { BackMaterial = matGroup };
            double scale = 1.0 - layer * 0.16;
            geom.Transform = new ScaleTransform3D(scale, scale, scale);
            group.Children.Add(geom);
        }

        var tg = new Transform3DGroup();
        tg.Children.Add(new RotateTransform3D(_rotX));
        tg.Children.Add(new RotateTransform3D(_rotY));
        group.Transform = tg;

        MeshContainer.Content = group;
    }

    private void OnRenderFrame(object? sender, EventArgs e)
    {
        _rotX.Angle = (_rotX.Angle + 1.4) % 360;
        _rotY.Angle = (_rotY.Angle + 2.1) % 360;
        _frames++;

        if (_fpsWatch.ElapsedMilliseconds >= 1000)
        {
            double fps = _frames / _fpsWatch.Elapsed.TotalSeconds;
            _frames = 0;
            _fpsWatch.Restart();

            var snap = _monitor.LatestSnapshot;
            if (snap.GpuTempC.HasValue && snap.GpuTempC > PeakGpuTempC)
                PeakGpuTempC = snap.GpuTempC.Value;

            HudStatsText.Text = $"FPS: {fps:F0} | GPU Temp: {(snap.GpuTempC?.ToString("F1") ?? "--")}°C | Hotspot: {(snap.GpuHotspotC?.ToString("F1") ?? "--")}°C | Carga: {(snap.GpuLoadPercent?.ToString("F0") ?? "--")}%";

            if (_thermalCutoffC > 0 && snap.GpuTempC.HasValue && snap.GpuTempC.Value >= _thermalCutoffC)
            {
                StoppedByThermalSafety = true;
                Close();
            }
        }
    }
}
