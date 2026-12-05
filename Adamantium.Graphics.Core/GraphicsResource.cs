using System;
using Adamantium.Core;

namespace Adamantium.Graphics.Core;

/// <summary>
/// Base class for all <see cref="GraphicsResource"/>.
/// </summary>
public abstract partial class GraphicsResource: DisposableObject
{
   private volatile bool _retired;

   /// <summary>Put in an effect's parameter, it says the pass leaves it empty on purpose - its shader does not read it
   /// there: the pass reads the stand-in descriptor and says nothing. A parameter merely never set, or set to null, is
   /// reported once as not bound.</summary>
   public static GraphicsResource UnboundResource { get; } = new LeftUnbound();

   /// <summary>
   /// <see cref="GraphicsDevice"/>
   /// </summary>
   public IGraphicsDevice GraphicsDevice { get; }

   /// <summary>The device memory this resource holds: its own allocation, or its share of a pooled block; 0 when it
   /// holds none.</summary>
   public virtual ulong DeviceMemoryBytes => 0;

   /// <summary>Whether it is handed to its device to be freed once the frames in flight are done, or disposed: a draw
   /// recorded after that does not sample it - a texture binds the stand-in in its place, its own slot not even looked
   /// up, as that one goes with the texture while the frame may still read it.</summary>
   public bool IsRetired => _retired || IsDisposing || IsDisposed;

   internal GraphicsResource()
   {
         
   }

   /// <summary>
   /// Constructor for <see cref="GraphicsResource"/>
   /// </summary>
   /// <param name="graphicsDevice">The device the resource lives on.</param>
   /// <param name="name">The resource's name, for debugging.</param>
   /// <exception cref="ArgumentNullException"><paramref name="graphicsDevice"/> is null.</exception>
   protected GraphicsResource(IGraphicsDevice graphicsDevice, string name = "")
   {
      ArgumentNullException.ThrowIfNull(graphicsDevice);
      GraphicsDevice = graphicsDevice;
      GraphicsDevice.AddResource(this);
      // Unregister on dispose so the wrapper isn't rooted by the device forever. Hooked via the Disposing event
      // because subclasses (Buffer, Texture, ...) override Dispose(bool) without calling base.
      Disposing += (_, _) => GraphicsDevice.RemoveResource(this);
      Name = name;
   }

   /// <summary>Marks it retired before the hand-over is stamped with the frames in flight: a draw that still found it
   /// alive is one of them.</summary>
   internal void MarkRetired() => _retired = true;
}
