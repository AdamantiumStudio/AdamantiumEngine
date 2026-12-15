namespace Adamantium.Multiverse
{
   /// <summary>
   /// Defines cursor, which will be set as <see cref="UniverseOutput"/> cursor
   /// </summary>
   public enum OutputCursor
   {
      /// <summary>
      /// Standard arrow
      /// </summary>
      Arrow,
      /// <summary>
      /// Standard arrow and small hourglass
      /// </summary>
      AppStarting,
      /// <summary>
      /// Crosshair
      /// </summary>
      CrossHair,
      /// <summary>
      /// Hand
      /// </summary>
      Hand,
      /// <summary>
      /// Arrow and question mark
      /// </summary>
      Help,
      /// <summary>
      /// I-beam
      /// </summary>
      IBeam,
      /// <summary>
      /// Slashed circle
      /// </summary>
      No,
      /// <summary>
      /// No visible cursor 
      /// </summary>
      None,
      /// <summary>
      /// Four-pointed arrow pointing north, south, east and west
      /// </summary>
      SizeAll,
      /// <summary>
      /// Double-pointed arrow pointing west and east
      /// </summary>
      SizeWE,
      /// <summary>
      /// Double-pointed arrow pointing northeast and southwest
      /// </summary>
      SizeNESW,
      /// <summary>
      /// Double-pointed arrow pointing north and south
      /// </summary>
      SizeNS,
      /// <summary>
      /// Double-pointed arrow pointing northwest and southeast
      /// </summary>
      SizeNWSE,
      /// <summary>
      /// Vertical arrow
      /// </summary>
      UpArrow,
      /// <summary>
      /// Hourglass
      /// </summary>
      Wait,
      /// <summary>
      /// Open hand: a press here picks something up to drag it
      /// </summary>
      Grab,
      /// <summary>
      /// Closed hand: something is carried, and a drop here moves it
      /// </summary>
      Grabbing,
      /// <summary>
      /// Arrow with a move badge: a drop here moves what is dragged
      /// </summary>
      DragMove,
      /// <summary>
      /// Arrow with a plus: a drop here copies what is dragged
      /// </summary>
      DragCopy,
      /// <summary>
      /// Arrow with a link badge: a drop here links to what is dragged
      /// </summary>
      DragLink
   }
}
