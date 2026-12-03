namespace Adamantium.Graphics.Core;

public abstract partial class GraphicsResource
{
   // What UnboundResource is: on no device, holding nothing.
   private sealed class LeftUnbound : GraphicsResource
   {
      public LeftUnbound()
      {
         Name = nameof(UnboundResource);
      }
   }
}
