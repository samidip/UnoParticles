using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Numerics;
using Silk.NET.Core.Native;
using Silk.NET.WebGPU;
using Uno.WinUI.Graphics3DWebGpu;
using UnoParticles.Models;
using WColor = Windows.UI.Color;
using WgpuBuffer = Silk.NET.WebGPU.Buffer;
using WgpuColor = Silk.NET.WebGPU.Color;

namespace UnoParticles.Rendering;

/// <summary>
/// A WebGPU surface that runs a WGSL compute shader to move particles around gravity wells,
/// then draws them as additive sprites. Every knob is a dependency property, so XAML drives the shader.
/// </summary>
public sealed unsafe partial class GravityParticlesCanvas : WebGpuCanvasElement
{
    private const int WorkgroupSize = 256;
    private const int ParticleStride = 16; // vec2f pos + vec2f vel

    // GPU objects (owned by Init/OnDestroy)
    private ComputePipeline* _computePipeline;
    private RenderPipeline* _particlePipeline;
    private RenderPipeline* _fadePipeline;
    private WgpuBuffer* _uniformBuffer;
    private WgpuBuffer* _particleBuffer;
    private BindGroup* _computeBindGroup;
    private BindGroup* _particleBindGroup;
    private BindGroup* _fadeBindGroup;
    private uint _allocatedCount;

    // Render-thread state
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastFrame;
    private double _fpsWindowStart;
    private int _fpsFrames;
    private uint _lastWidth, _lastHeight;
    private int _seededVersion = -1;
    private bool _needsClear = true;

    // Snapshots written on the UI thread, read on the render thread
    private volatile Settings _settings = new();
    private volatile Vector4[] _wells = [];

    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private INotifyCollectionChanged? _observedWells;

    public GravityParticlesCanvas()
    {
        Loaded += (_, _) => Capture();
    }

    #region Dependency properties

    public static readonly DependencyProperty ParticleCountProperty = Register(nameof(ParticleCount), typeof(int), 262_144);
    public int ParticleCount { get => (int)GetValue(ParticleCountProperty); set => SetValue(ParticleCountProperty, value); }

    public static readonly DependencyProperty GravityProperty = Register(nameof(Gravity), typeof(double), 1.0);
    public double Gravity { get => (double)GetValue(GravityProperty); set => SetValue(GravityProperty, value); }

    public static readonly DependencyProperty SwirlProperty = Register(nameof(Swirl), typeof(double), 0.25);
    public double Swirl { get => (double)GetValue(SwirlProperty); set => SetValue(SwirlProperty, value); }

    public static readonly DependencyProperty DampingProperty = Register(nameof(Damping), typeof(double), 0.995);
    public double Damping { get => (double)GetValue(DampingProperty); set => SetValue(DampingProperty, value); }

    public static readonly DependencyProperty TrailProperty = Register(nameof(Trail), typeof(double), 0.85);
    public double Trail { get => (double)GetValue(TrailProperty); set => SetValue(TrailProperty, value); }

    public static readonly DependencyProperty PointSizeProperty = Register(nameof(PointSize), typeof(double), 2.0);
    public double PointSize { get => (double)GetValue(PointSizeProperty); set => SetValue(PointSizeProperty, value); }

    public static readonly DependencyProperty BrightnessProperty = Register(nameof(Brightness), typeof(double), 0.35);
    public double Brightness { get => (double)GetValue(BrightnessProperty); set => SetValue(BrightnessProperty, value); }

    public static readonly DependencyProperty TimeScaleProperty = Register(nameof(TimeScale), typeof(double), 1.0);
    public double TimeScale { get => (double)GetValue(TimeScaleProperty); set => SetValue(TimeScaleProperty, value); }

    public static readonly DependencyProperty ForceLawProperty = Register(nameof(ForceLaw), typeof(int), 0);
    public int ForceLaw { get => (int)GetValue(ForceLawProperty); set => SetValue(ForceLawProperty, value); }

    public static readonly DependencyProperty SlowColorProperty = Register(nameof(SlowColor), typeof(WColor), WColor.FromArgb(255, 70, 60, 255));
    public WColor SlowColor { get => (WColor)GetValue(SlowColorProperty); set => SetValue(SlowColorProperty, value); }

    public static readonly DependencyProperty FastColorProperty = Register(nameof(FastColor), typeof(WColor), WColor.FromArgb(255, 255, 90, 200));
    public WColor FastColor { get => (WColor)GetValue(FastColorProperty); set => SetValue(FastColorProperty, value); }

    public static readonly DependencyProperty IsPausedProperty = Register(nameof(IsPaused), typeof(bool), false);
    public bool IsPaused { get => (bool)GetValue(IsPausedProperty); set => SetValue(IsPausedProperty, value); }

    /// <summary>Bump to re-seed the particles.</summary>
    public static readonly DependencyProperty SeedVersionProperty = Register(nameof(SeedVersion), typeof(int), 0);
    public int SeedVersion { get => (int)GetValue(SeedVersionProperty); set => SetValue(SeedVersionProperty, value); }

    public static readonly DependencyProperty WellsProperty = DependencyProperty.Register(
        nameof(Wells), typeof(IList<GravityWell>), typeof(GravityParticlesCanvas),
        new PropertyMetadata(null, (d, e) => ((GravityParticlesCanvas)d).OnWellsChanged(e.OldValue, e.NewValue)));
    public IList<GravityWell>? Wells { get => (IList<GravityWell>?)GetValue(WellsProperty); set => SetValue(WellsProperty, value); }

    public static readonly DependencyProperty FramesPerSecondProperty = DependencyProperty.Register(
        nameof(FramesPerSecond), typeof(double), typeof(GravityParticlesCanvas), new PropertyMetadata(0.0));
    /// <summary>Measured frame rate, updated twice a second. Bind to it; don't set it.</summary>
    public double FramesPerSecond { get => (double)GetValue(FramesPerSecondProperty); set => SetValue(FramesPerSecondProperty, value); }

    private static DependencyProperty Register(string name, Type type, object defaultValue)
        => DependencyProperty.Register(name, type, typeof(GravityParticlesCanvas),
            new PropertyMetadata(defaultValue, (d, _) => ((GravityParticlesCanvas)d).Capture()));

    #endregion

    #region UI-thread snapshots

    private sealed record Settings
    {
        public uint Count { get; init; } = 262_144;
        public float Gravity { get; init; } = 1f;
        public float Swirl { get; init; } = 0.25f;
        public float Damping { get; init; } = 0.995f;
        public float Trail { get; init; } = 0.85f;
        public float PointSize { get; init; } = 2f;
        public float Brightness { get; init; } = 0.35f;
        public float TimeScale { get; init; } = 1f;
        public uint ForceLaw { get; init; }
        public Vector4 Slow { get; init; }
        public Vector4 Fast { get; init; }
        public bool Paused { get; init; }
        public int SeedVersion { get; init; }
        public float Scale { get; init; } = 1f;
    }

    private void Capture()
    {
        _settings = new Settings
        {
            Count = (uint)Math.Clamp(ParticleCount, WorkgroupSize, 4_194_304),
            Gravity = (float)Gravity,
            Swirl = (float)Swirl,
            Damping = (float)Damping,
            Trail = (float)Trail,
            PointSize = (float)PointSize,
            Brightness = (float)Brightness,
            TimeScale = (float)TimeScale,
            ForceLaw = (uint)ForceLaw,
            Slow = ToVector(SlowColor),
            Fast = ToVector(FastColor),
            Paused = IsPaused,
            SeedVersion = SeedVersion,
            Scale = (float)(XamlRoot?.RasterizationScale ?? 1.0),
        };
    }

    private static Vector4 ToVector(WColor c) => new(c.R / 255f, c.G / 255f, c.B / 255f, 1f);

    private void OnWellsChanged(object? oldValue, object? newValue)
    {
        if (_observedWells is not null)
        {
            _observedWells.CollectionChanged -= OnWellCollectionChanged;
        }
        if (oldValue is IEnumerable<GravityWell> oldWells)
        {
            foreach (var w in oldWells) w.PropertyChanged -= OnWellPropertyChanged;
        }

        _observedWells = newValue as INotifyCollectionChanged;
        if (_observedWells is not null)
        {
            _observedWells.CollectionChanged += OnWellCollectionChanged;
        }
        if (newValue is IEnumerable<GravityWell> newWells)
        {
            foreach (var w in newWells) w.PropertyChanged += OnWellPropertyChanged;
        }

        CaptureWells();
    }

    private void OnWellCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null) foreach (GravityWell w in e.OldItems) w.PropertyChanged -= OnWellPropertyChanged;
        if (e.NewItems is not null) foreach (GravityWell w in e.NewItems) w.PropertyChanged += OnWellPropertyChanged;
        CaptureWells();
    }

    private void OnWellPropertyChanged(object? sender, PropertyChangedEventArgs e) => CaptureWells();

    private void CaptureWells()
        => _wells = Wells?.Take(SimulationParams.MaxWells).Select(w => new Vector4((float)w.X, (float)w.Y, (float)w.Mass, 0)).ToArray() ?? [];

    #endregion

    #region WebGPU lifecycle

    protected override void Init(WebGpuCanvasContext context)
    {
        var wgpu = context.Api;
        var device = context.Device;

        var uniformDescriptor = new BufferDescriptor
        {
            Size = (ulong)sizeof(SimulationParams),
            Usage = BufferUsage.Uniform | BufferUsage.CopyDst,
        };
        _uniformBuffer = wgpu.DeviceCreateBuffer(device, &uniformDescriptor);

        // Compute pipeline
        var computeModule = CreateShaderModule(context, ParticleShaders.Compute);
        var simulate = (byte*)SilkMarshal.StringToPtr("simulate");
        var computeDescriptor = new ComputePipelineDescriptor
        {
            Compute = new ProgrammableStageDescriptor { Module = computeModule, EntryPoint = simulate },
        };
        _computePipeline = wgpu.DeviceCreateComputePipeline(device, &computeDescriptor);
        wgpu.ShaderModuleRelease(computeModule);
        SilkMarshal.Free((nint)simulate);

        // Render pipelines
        var renderModule = CreateShaderModule(context, ParticleShaders.Render);

        var additive = new BlendState
        {
            Color = new BlendComponent { Operation = BlendOperation.Add, SrcFactor = BlendFactor.One, DstFactor = BlendFactor.One },
            Alpha = new BlendComponent { Operation = BlendOperation.Add, SrcFactor = BlendFactor.Zero, DstFactor = BlendFactor.One },
        };
        var particleAttribute = new VertexAttribute { Format = VertexFormat.Float32x4, Offset = 0, ShaderLocation = 0 };
        var particleLayout = new VertexBufferLayout
        {
            ArrayStride = ParticleStride,
            StepMode = VertexStepMode.Instance,
            AttributeCount = 1,
            Attributes = &particleAttribute,
        };
        _particlePipeline = CreateRenderPipeline(context, renderModule, "vs_particle", "fs_particle", &additive, &particleLayout);

        var over = new BlendState
        {
            Color = new BlendComponent { Operation = BlendOperation.Add, SrcFactor = BlendFactor.One, DstFactor = BlendFactor.OneMinusSrcAlpha },
            Alpha = new BlendComponent { Operation = BlendOperation.Add, SrcFactor = BlendFactor.One, DstFactor = BlendFactor.OneMinusSrcAlpha },
        };
        _fadePipeline = CreateRenderPipeline(context, renderModule, "vs_fade", "fs_fade", &over, null);
        wgpu.ShaderModuleRelease(renderModule);

        _particleBindGroup = CreateUniformBindGroup(context, wgpu.RenderPipelineGetBindGroupLayout(_particlePipeline, 0));
        _fadeBindGroup = CreateUniformBindGroup(context, wgpu.RenderPipelineGetBindGroupLayout(_fadePipeline, 0));

        _seededVersion = -1;
        _needsClear = true;
        _lastFrame = _clock.Elapsed.TotalSeconds;
        Capture();
        CaptureWells();
    }

    protected override void OnDestroy(WebGpuCanvasContext context)
    {
        var wgpu = context.Api;
        ReleaseParticles(context);
        if (_particleBindGroup is not null) wgpu.BindGroupRelease(_particleBindGroup);
        if (_fadeBindGroup is not null) wgpu.BindGroupRelease(_fadeBindGroup);
        if (_computePipeline is not null) wgpu.ComputePipelineRelease(_computePipeline);
        if (_particlePipeline is not null) wgpu.RenderPipelineRelease(_particlePipeline);
        if (_fadePipeline is not null) wgpu.RenderPipelineRelease(_fadePipeline);
        if (_uniformBuffer is not null) wgpu.BufferRelease(_uniformBuffer);
        _particleBindGroup = _fadeBindGroup = null;
        _computePipeline = null;
        _particlePipeline = _fadePipeline = null;
        _uniformBuffer = null;
    }

    protected override void RenderOverride(WebGpuCanvasContext context)
    {
        var wgpu = context.Api;
        var settings = _settings;
        var wells = _wells;
        uint width = (uint)context.PixelWidth, height = (uint)context.PixelHeight;
        float aspect = width / (float)Math.Max(1u, height);

        if (width != _lastWidth || height != _lastHeight)
        {
            _lastWidth = width;
            _lastHeight = height;
            _needsClear = true;
        }

        if (_allocatedCount != settings.Count || _seededVersion != settings.SeedVersion)
        {
            SeedParticles(context, settings.Count, aspect);
            _seededVersion = settings.SeedVersion;
        }

        // Timing
        var now = _clock.Elapsed.TotalSeconds;
        var frameDt = Math.Min(now - _lastFrame, 1.0 / 30.0);
        _lastFrame = now;
        UpdateFps(now);

        // Uniforms
        var p = new SimulationParams
        {
            ColorA = settings.Slow,
            ColorB = settings.Fast,
            Background = new Vector4(0.012f, 0.01f, 0.03f, 1f),
            Dt = settings.Paused ? 0f : (float)frameDt * settings.TimeScale,
            Gravity = settings.Gravity,
            Damping = settings.Damping,
            Softening = settings.ForceLaw == 0 ? 0.0025f : 0.01f,
            Aspect = aspect,
            Count = _allocatedCount,
            WellCount = (uint)wells.Length,
            Time = (float)now,
            PointSize = settings.PointSize * settings.Scale,
            ResX = width,
            ResY = height,
            Swirl = settings.Swirl,
            Fade = 1f - settings.Trail,
            // Normalize to 262K so changing the count doesn't blow out (or starve) the additive blend
            Brightness = settings.Brightness * MathF.Sqrt(262_144f / _allocatedCount),
            ForceLaw = settings.ForceLaw,
            MaxSpeed = 3f,
        };
        for (var i = 0; i < wells.Length; i++)
        {
            p.Wells[i * 4 + 0] = (wells[i].X * 2f - 1f) * aspect;
            p.Wells[i * 4 + 1] = 1f - wells[i].Y * 2f;
            p.Wells[i * 4 + 2] = wells[i].Z;
        }
        wgpu.QueueWriteBuffer(context.Queue, _uniformBuffer, 0, &p, (nuint)sizeof(SimulationParams));

        var encoder = wgpu.DeviceCreateCommandEncoder(context.Device, null);

        // 1. Compute: integrate particles
        if (!settings.Paused)
        {
            var computePassDescriptor = new ComputePassDescriptor();
            var compute = wgpu.CommandEncoderBeginComputePass(encoder, &computePassDescriptor);
            wgpu.ComputePassEncoderSetPipeline(compute, _computePipeline);
            wgpu.ComputePassEncoderSetBindGroup(compute, 0, _computeBindGroup, 0, null);
            wgpu.ComputePassEncoderDispatchWorkgroups(compute, (_allocatedCount + WorkgroupSize - 1) / WorkgroupSize, 1, 1);
            wgpu.ComputePassEncoderEnd(compute);
            wgpu.ComputePassEncoderRelease(compute);
        }

        // 2. Render: fade previous frame for trails, then add the particles on top
        var attachment = new RenderPassColorAttachment
        {
            View = context.TargetView,
            DepthSlice = uint.MaxValue,
            LoadOp = _needsClear ? LoadOp.Clear : LoadOp.Load,
            StoreOp = StoreOp.Store,
            ClearValue = new WgpuColor(p.Background.X, p.Background.Y, p.Background.Z, 1),
        };
        _needsClear = false;

        var passDescriptor = new RenderPassDescriptor { ColorAttachmentCount = 1, ColorAttachments = &attachment };
        var pass = wgpu.CommandEncoderBeginRenderPass(encoder, &passDescriptor);

        wgpu.RenderPassEncoderSetPipeline(pass, _fadePipeline);
        wgpu.RenderPassEncoderSetBindGroup(pass, 0, _fadeBindGroup, 0, null);
        wgpu.RenderPassEncoderDraw(pass, 3, 1, 0, 0);

        wgpu.RenderPassEncoderSetPipeline(pass, _particlePipeline);
        wgpu.RenderPassEncoderSetBindGroup(pass, 0, _particleBindGroup, 0, null);
        wgpu.RenderPassEncoderSetVertexBuffer(pass, 0, _particleBuffer, 0, (ulong)_allocatedCount * ParticleStride);
        wgpu.RenderPassEncoderDraw(pass, 6, _allocatedCount, 0, 0);

        wgpu.RenderPassEncoderEnd(pass);
        wgpu.RenderPassEncoderRelease(pass);

        var commands = wgpu.CommandEncoderFinish(encoder, null);
        wgpu.QueueSubmit(context.Queue, 1, &commands);
        wgpu.CommandBufferRelease(commands);
        wgpu.CommandEncoderRelease(encoder);

        Invalidate(); // keep animating
    }

    #endregion

    #region Helpers

    private void SeedParticles(WebGpuCanvasContext context, uint count, float aspect)
    {
        var wgpu = context.Api;
        if (_allocatedCount != count)
        {
            ReleaseParticles(context);

            var descriptor = new BufferDescriptor
            {
                Size = (ulong)count * ParticleStride,
                Usage = BufferUsage.Storage | BufferUsage.Vertex | BufferUsage.CopyDst,
            };
            _particleBuffer = wgpu.DeviceCreateBuffer(context.Device, &descriptor);
            _allocatedCount = count;

            var entries = stackalloc BindGroupEntry[2];
            entries[0] = new BindGroupEntry { Binding = 0, Buffer = _uniformBuffer, Size = (ulong)sizeof(SimulationParams) };
            entries[1] = new BindGroupEntry { Binding = 1, Buffer = _particleBuffer, Size = descriptor.Size };
            var layout = wgpu.ComputePipelineGetBindGroupLayout(_computePipeline, 0);
            var bindGroupDescriptor = new BindGroupDescriptor { Layout = layout, EntryCount = 2, Entries = entries };
            _computeBindGroup = wgpu.DeviceCreateBindGroup(context.Device, &bindGroupDescriptor);
            wgpu.BindGroupLayoutRelease(layout);
        }

        // A rotating galactic disc so the first frame already looks alive.
        var data = new float[count * 4];
        var rng = new Random();
        for (var i = 0; i < count; i++)
        {
            var angle = rng.NextDouble() * Math.Tau;
            var radius = 0.15 + Math.Pow(rng.NextDouble(), 0.7) * 0.85;
            var speed = 0.9 / Math.Sqrt(radius) * (0.7 + rng.NextDouble() * 0.3);
            data[i * 4 + 0] = (float)(Math.Cos(angle) * radius * aspect * 0.9);
            data[i * 4 + 1] = (float)(Math.Sin(angle) * radius * 0.9);
            data[i * 4 + 2] = (float)(-Math.Sin(angle) * speed);
            data[i * 4 + 3] = (float)(Math.Cos(angle) * speed);
        }
        fixed (float* ptr = data)
        {
            wgpu.QueueWriteBuffer(context.Queue, _particleBuffer, 0, ptr, (nuint)(data.Length * sizeof(float)));
        }
        _needsClear = true;
    }

    private void ReleaseParticles(WebGpuCanvasContext context)
    {
        if (_computeBindGroup is not null) context.Api.BindGroupRelease(_computeBindGroup);
        if (_particleBuffer is not null)
        {
            context.Api.BufferDestroy(_particleBuffer);
            context.Api.BufferRelease(_particleBuffer);
        }
        _computeBindGroup = null;
        _particleBuffer = null;
        _allocatedCount = 0;
    }

    private BindGroup* CreateUniformBindGroup(WebGpuCanvasContext context, BindGroupLayout* layout)
    {
        var entry = new BindGroupEntry { Binding = 0, Buffer = _uniformBuffer, Size = (ulong)sizeof(SimulationParams) };
        var descriptor = new BindGroupDescriptor { Layout = layout, EntryCount = 1, Entries = &entry };
        var group = context.Api.DeviceCreateBindGroup(context.Device, &descriptor);
        context.Api.BindGroupLayoutRelease(layout);
        return group;
    }

    private static ShaderModule* CreateShaderModule(WebGpuCanvasContext context, string source)
    {
        var code = (byte*)SilkMarshal.StringToPtr(source);
        var wgsl = new ShaderModuleWGSLDescriptor { Chain = new ChainedStruct { SType = SType.ShaderModuleWgslDescriptor }, Code = code };
        var descriptor = new ShaderModuleDescriptor { NextInChain = &wgsl.Chain };
        var module = context.Api.DeviceCreateShaderModule(context.Device, &descriptor);
        SilkMarshal.Free((nint)code);
        return module;
    }

    private static RenderPipeline* CreateRenderPipeline(
        WebGpuCanvasContext context, ShaderModule* module, string vertexEntry, string fragmentEntry,
        BlendState* blend, VertexBufferLayout* vertexBuffer)
    {
        var vs = (byte*)SilkMarshal.StringToPtr(vertexEntry);
        var fs = (byte*)SilkMarshal.StringToPtr(fragmentEntry);

        var target = new ColorTargetState { Format = context.TargetFormat, Blend = blend, WriteMask = ColorWriteMask.All };
        var fragment = new FragmentState { Module = module, EntryPoint = fs, TargetCount = 1, Targets = &target };
        var descriptor = new RenderPipelineDescriptor
        {
            Vertex = new VertexState
            {
                Module = module,
                EntryPoint = vs,
                BufferCount = vertexBuffer is null ? 0u : 1u,
                Buffers = vertexBuffer,
            },
            Fragment = &fragment,
            Primitive = new PrimitiveState { Topology = PrimitiveTopology.TriangleList },
            Multisample = new MultisampleState { Count = 1, Mask = uint.MaxValue },
        };
        var pipeline = context.Api.DeviceCreateRenderPipeline(context.Device, &descriptor);

        SilkMarshal.Free((nint)vs);
        SilkMarshal.Free((nint)fs);
        return pipeline;
    }

    private void UpdateFps(double now)
    {
        _fpsFrames++;
        var elapsed = now - _fpsWindowStart;
        if (elapsed < 0.5)
        {
            return;
        }
        var fps = _fpsFrames / elapsed;
        _fpsFrames = 0;
        _fpsWindowStart = now;
        _dispatcher.TryEnqueue(() => FramesPerSecond = Math.Round(fps));
    }

    #endregion
}
