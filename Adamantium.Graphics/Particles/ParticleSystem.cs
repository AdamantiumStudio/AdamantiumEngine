using System;
using Adamantium.Core;
using Adamantium.FX;
using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Particles;

// The pool, the free list and two lists of the living live on the card; each step reads one list and writes the other.
internal sealed class ParticleSystem : DisposableObject, IParticleSystem
{
    private const ulong ParticleBytes = 48;
    private const uint GroupSize = 64;
    private const float Radians = MathF.PI / 180f;

    private readonly IGraphicsDevice device;
    private readonly ParticlesEffect effect;

    private Buffer particles;
    private Buffer free;
    private Buffer firstLiving;
    private Buffer secondLiving;
    private Buffer counters;
    private Buffer arguments;
    private int capacity;
    private bool resetting = true;
    private bool stepped;
    private bool readsFirst = true;
    private float owed;
    private uint bursting;
    private float quietFor = float.MaxValue;
    private float time;
    private uint step;
    private Matrix4x4F emitter = Matrix4x4F.Identity;

    public ParticleSystem(IGraphicsDevice device, IParticleSettings settings)
    {
        this.device = device;
        Settings = settings;
        effect = ToDispose(new ParticlesEffect(device));
    }

    public IParticleSettings Settings { get; set; }

    // The list the last step wrote, which is drawn.
    private Buffer Survivors => readsFirst ? firstLiving : secondLiving;

    public void Step(float deltaTime, Matrix4x4F emitter)
    {
        var wanted = Math.Max(1, Settings.Capacity);
        if (wanted != capacity)
        {
            Allocate(wanted);
        }

        // Last frame's draw read what this step writes.
        WaitForTheDraw();
        if (resetting)
        {
            effect.Particles.SetValue(particles.GetDeviceAddress());
            effect.Free.SetValue(free.GetDeviceAddress());
            effect.Counters.SetValue(counters.GetDeviceAddress());
            effect.Arguments.SetValue(arguments.GetDeviceAddress());
            effect.Capacity.SetValue((uint)capacity);
            effect.ParticlesResetPass.Apply();
            device.Dispatch(Groups((uint)capacity));
            SettleAll();
            resetting = false;
            readsFirst = true;
            owed = 0;
        }

        var asked = Ask(deltaTime);
        this.emitter = emitter;
        SetStep(deltaTime, asked);

        effect.ParticlesBeginPass.Apply();
        device.Dispatch(1);
        Settle(counters);
        if (asked > 0)
        {
            effect.ParticlesEmitPass.Apply();
            device.Dispatch(Groups(asked));
            SettleAll();
        }

        effect.ParticlesSimulatePass.Apply();
        device.Dispatch(Groups((uint)capacity));
        SettleAll();
        effect.ParticlesFinishPass.Apply();
        device.Dispatch(1);
        HandToTheDraw();

        readsFirst = !readsFirst;
        time += deltaTime;
        step++;
        stepped = true;
    }

    public void Draw(Matrix4x4F world, Matrix4x4F view, Matrix4x4F viewProjection)
    {
        if (!stepped)
        {
            return;
        }

        var settings = Settings;
        effect.Particles.SetValue(particles.GetDeviceAddress());
        effect.Survivors.SetValue(Survivors.GetDeviceAddress());
        effect.World.SetValue(settings.Space == ParticleSpace.Emitter ? emitter * world : world);
        effect.ViewProjection.SetValue(viewProjection);
        effect.CameraRight.SetValue(new Vector3F(view.M11, view.M21, view.M31));
        effect.CameraUp.SetValue(new Vector3F(view.M12, view.M22, view.M32));
        effect.StartColor.SetValue(settings.ColorStart);
        effect.MiddleColor.SetValue(settings.ColorMiddle);
        effect.EndColor.SetValue(settings.ColorEnd);
        effect.Opacity.SetValue(new Vector3F(settings.OpacityStart, settings.OpacityMiddle, settings.OpacityEnd));
        effect.Size.SetValue(new Vector3F(settings.SizeStart, settings.SizeMiddle, settings.SizeEnd));
        effect.Middle.SetValue(Math.Clamp(settings.Middle, 0.01f, 0.99f));
        effect.Softness.SetValue(Math.Clamp(settings.Softness, 0.01f, 1f));
        effect.Look.SetValue((uint)settings.Look);

        // What the draw sets is given back after it, so what is drawn next finds the device as it left it.
        var vertexType = device.VertexType;
        var topology = device.PrimitiveTopology;
        var cullMode = device.CullMode;
        var blend = device.ColorBlendEquation;
        var depthTest = device.DepthTestEnabled;
        var depthWrite = device.DepthWriteEnable;
        device.VertexType = null;
        device.PrimitiveTopology = PrimitiveTopology.TriangleList;
        device.CullMode = CullModeFlagBits.None;
        // Added, its coverage summed too, so a frame that keeps its coverage in alpha counts the light as covering it.
        device.ColorBlendEquation = settings.IsAdditive ? ColorBlendEquations.Sum : ColorBlendEquations.Premultiplied;
        device.DepthTestEnabled = true;
        device.DepthWriteEnable = false;
        try
        {
            effect.ParticlesDrawPass.Apply();
            device.DrawIndirect(arguments, 0, 1);
        }
        finally
        {
            device.VertexType = vertexType;
            device.PrimitiveTopology = topology;
            device.CullMode = cullMode;
            device.ColorBlendEquation = blend;
            device.DepthTestEnabled = depthTest;
            device.DepthWriteEnable = depthWrite;
        }
    }

    public bool IsQuiet => bursting == 0 && Settings.Rate <= 0 && quietFor > Math.Max(Settings.LifeMin, Settings.LifeMax);

    public void Burst(int count)
    {
        bursting += (uint)Math.Max(count, 0);
    }

    public void Restart()
    {
        resetting = true;
        stepped = false;
        bursting = 0;
        quietFor = float.MaxValue;
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            Release();
        }

        base.Dispose(disposeManagedResources);
    }

    private static uint Groups(uint count) => (count + GroupSize - 1) / GroupSize;

    // Whole particles owed by the rate so far and the bursts asked for, as many as fit; the rest of the rate's carried.
    private uint Ask(float deltaTime)
    {
        var burst = bursting;
        bursting = 0;
        var rate = Settings.Rate;
        if (rate <= 0 || deltaTime <= 0)
        {
            owed = 0;
        }
        else
        {
            owed += rate * deltaTime;
        }

        var fromRate = (uint)MathF.Floor(owed);
        owed -= fromRate;
        var asked = (uint)Math.Min((ulong)fromRate + burst, (ulong)capacity);
        quietFor = asked > 0 ? 0 : quietFor + Math.Max(deltaTime, 0);
        return asked;
    }

    private void SetStep(float deltaTime, uint asked)
    {
        var settings = Settings;
        var living = readsFirst ? firstLiving : secondLiving;
        var survivors = readsFirst ? secondLiving : firstLiving;
        effect.Particles.SetValue(particles.GetDeviceAddress());
        effect.Free.SetValue(free.GetDeviceAddress());
        effect.Living.SetValue(living.GetDeviceAddress());
        effect.Survivors.SetValue(survivors.GetDeviceAddress());
        effect.Counters.SetValue(counters.GetDeviceAddress());
        effect.Arguments.SetValue(arguments.GetDeviceAddress());
        effect.Capacity.SetValue((uint)capacity);
        effect.Asked.SetValue(asked);
        effect.LivingCount.SetValue(readsFirst ? 3u : 4u);
        effect.SurvivorCount.SetValue(readsFirst ? 4u : 3u);
        effect.Step.SetValue(step);
        effect.Seed.SetValue(settings.Seed);
        effect.DeltaTime.SetValue(deltaTime);
        effect.Time.SetValue(time);
        effect.Emitter.SetValue(settings.Space == ParticleSpace.World ? emitter : Matrix4x4F.Identity);
        effect.Shape.SetValue((uint)settings.Shape);
        effect.ShapeSize.SetValue(settings.ShapeSize);
        effect.Direction.SetValue(settings.Direction);
        effect.Spread.SetValue(Math.Clamp(settings.Spread, 0f, 180f) * Radians);
        effect.Flat.SetValue(settings.IsFlat ? 1u : 0u);
        effect.Speed.SetValue(new Vector2F(settings.SpeedMin, Math.Max(settings.SpeedMin, settings.SpeedMax)));
        effect.Life.SetValue(new Vector2F(settings.LifeMin, Math.Max(settings.LifeMin, settings.LifeMax)));
        effect.Spin.SetValue(new Vector2F(settings.SpinMin * Radians, Math.Max(settings.SpinMin, settings.SpinMax) * Radians));
        effect.SizeSpread.SetValue(Math.Clamp(settings.SizeSpread, 0f, 0.95f));
        effect.Gravity.SetValue(settings.Gravity);
        effect.Drag.SetValue(Math.Max(0f, settings.Drag));
        effect.Turbulence.SetValue(Math.Max(0f, settings.Turbulence));
        effect.TurbulenceScale.SetValue(settings.TurbulenceScale);
    }

    private void Allocate(int count)
    {
        Release();
        capacity = count;
        var listBytes = (ulong)count * sizeof(uint);
        particles = New((ulong)count * ParticleBytes, BufferUsageFlags.StorageBuffer);
        free = New(listBytes, BufferUsageFlags.StorageBuffer);
        firstLiving = New(listBytes, BufferUsageFlags.StorageBuffer);
        secondLiving = New(listBytes, BufferUsageFlags.StorageBuffer);
        counters = New(5 * sizeof(uint), BufferUsageFlags.StorageBuffer);
        arguments = New(4 * sizeof(uint), BufferUsageFlags.IndirectBuffer);
        resetting = true;
        stepped = false;
    }

    private Buffer New(ulong bytes, BufferUsageFlags usage) =>
        Buffer.New(device, bytes, usage | BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress);

    // Frames still in flight may read them: the device lets them go once those are done.
    private void Release()
    {
        foreach (var buffer in new[] { particles, free, firstLiving, secondLiving, counters, arguments })
        {
            if (buffer != null)
            {
                device.MainDevice.RetireResource(buffer);
            }
        }

        particles = free = firstLiving = secondLiving = counters = arguments = null;
    }

    private void Settle(Buffer buffer) => device.BufferBarrier(buffer,
        PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderWriteBit,
        PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderReadBit | AccessFlagBits2.ShaderWriteBit);

    private void SettleAll()
    {
        Settle(particles);
        Settle(free);
        Settle(firstLiving);
        Settle(secondLiving);
        Settle(counters);
    }

    private void WaitForTheDraw()
    {
        foreach (var buffer in new[] { particles, firstLiving, secondLiving })
        {
            device.BufferBarrier(buffer,
                PipelineStageFlagBits2.VertexShaderBit, AccessFlagBits2.ShaderReadBit,
                PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderReadBit | AccessFlagBits2.ShaderWriteBit);
        }

        device.BufferBarrier(arguments,
            PipelineStageFlagBits2.DrawIndirectBit, AccessFlagBits2.IndirectCommandReadBit,
            PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderWriteBit);
    }

    private void HandToTheDraw()
    {
        device.BufferBarrier(arguments,
            PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderWriteBit,
            PipelineStageFlagBits2.DrawIndirectBit, AccessFlagBits2.IndirectCommandReadBit);
        foreach (var buffer in new[] { particles, firstLiving, secondLiving })
        {
            device.BufferBarrier(buffer,
                PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderWriteBit,
                PipelineStageFlagBits2.VertexShaderBit, AccessFlagBits2.ShaderReadBit);
        }
    }
}
