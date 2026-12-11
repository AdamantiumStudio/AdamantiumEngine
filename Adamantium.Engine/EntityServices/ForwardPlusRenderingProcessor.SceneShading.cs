using System;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.EffectsCompiler;
using Adamantium.FX;
using Adamantium.Graphics.Core.EffectsFramework;
using Serilog;

namespace Adamantium.Engine.EntityServices;

// The effect the scene is drawn with: the engine's own, or the one the world's module builds on it.
public partial class ForwardPlusRenderingProcessor
{
    // The module's effect that could not be made, or lacks a pass of the engine's: not tried again.
    private EffectData refusedEffect;
    // What the effect was made of: what it runs changes as its source is compiled again.
    private EffectData madeOf;

    private ISceneShading SceneShading
    {
        get
        {
            var services = EntityWorld?.GetServices<ISceneShading>();
            return services?.Length > 0 ? services[0] : null;
        }
    }

    // The effect made, or made anew once another is to draw the scene; the old one let go once its frames are done.
    private void ReadyEffect()
    {
        var wanted = SceneShading?.Effect;
        if (wanted == null || ReferenceEquals(wanted, refusedEffect))
        {
            wanted = ForwardPlusEffect.Compiled;
        }

        if (effect != null && ReferenceEquals(madeOf, wanted))
        {
            return;
        }

        if (effect != null)
        {
            GraphicsDevice.AddToDeferDisposeQueue(effect);
        }

        effect = MakeEffect(wanted);
    }

    private ForwardPlusEffect MakeEffect(EffectData wanted)
    {
        if (!ReferenceEquals(wanted, ForwardPlusEffect.Compiled))
        {
            try
            {
                if (MissingPassOf(wanted) is not { } missing)
                {
                    var made = new ForwardPlusEffect(GraphicsDevice, wanted);
                    madeOf = wanted;
                    return made;
                }

                Log.Logger.Error("The scene shading {Effect} has no pass {Pass}; the engine's own is used",
                    wanted.Description.Name, missing);
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "The scene shading {Effect} could not be made; the engine's own is used",
                    wanted.Description.Name);
            }

            refusedEffect = wanted;
        }

        madeOf = ForwardPlusEffect.Compiled;
        return new ForwardPlusEffect(GraphicsDevice);
    }

    private static string MissingPassOf(EffectData wanted)
    {
        foreach (var technique in ForwardPlusEffect.Compiled.Description.Techniques)
        {
            var same = wanted.Description.Techniques.Find(other => other.Name == technique.Name);
            foreach (var pass in technique.Passes)
            {
                if (same == null || !same.Passes.Exists(other => other.Name == pass.Name))
                {
                    return $"{technique.Name}.{pass.Name}";
                }
            }
        }

        return null;
    }

    // What the module's effect reads of a view through camera; none without it, or when it fails - said in the log.
    private void SetSceneShading(Camera camera)
    {
        effect.SceneData.SetValue(SceneDataOf(camera));
    }

    private ulong SceneDataOf(Camera camera)
    {
        if (SceneShading is not { } shading || !ReferenceEquals(madeOf, shading.Effect))
        {
            return 0;
        }

        try
        {
            return shading.Upload(GraphicsDevice, Scene, camera);
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "{Shading} failed to ready the scene's shading", shading.GetType().Name);
            return 0;
        }
    }

    // The pass a material's own technique draws its surface by; null for none, when its lighting model's does.
    private IEffectPass ShadingPassOf(MaterialShading shading, bool skinned, bool masked, bool seeThrough)
    {
        if (shading == null || effect.Techniques[shading.Technique] is not { } technique)
        {
            return null;
        }

        return technique.Passes[(skinned, masked, seeThrough) switch
        {
            (false, _, true) => "Weighted",
            (true, _, true) => "SkinnedWeighted",
            (false, true, _) => "Masked",
            (true, true, _) => "SkinnedMasked",
            (false, _, _) => "Opaque",
            _ => "SkinnedOpaque"
        }];
    }

    // What a material's own technique reads of entity's copy; a failure is said in the log.
    private bool TryUpload(MaterialShading shading, Entity entity, out ulong data)
    {
        try
        {
            data = shading.Upload(GraphicsDevice, entity);
            return true;
        }
        catch (Exception exception)
        {
            Log.Logger.Error(exception, "{Shading} failed to ready {Entity}; its lighting model draws it",
                shading.GetType().Name, entity.Name);
            data = 0;
            return false;
        }
    }
}
