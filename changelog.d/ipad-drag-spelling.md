### Added

- `Adamantium.IOS`: drags to and from other applications (`UIDragInteraction`, `UIDropInteraction`, `UIDragItem`,
  `UIDragDropSession`, `UIDragAnimating`, `UITargetedDragPreview`), the system's spelling (`UITextChecker`) and
  a picture of a part of a view (`UIView.CreateSnapshot`).
- `Adamantium.Apple`: `NSItemProvider`, what a drag carries, and blocks of one call that hold an object until the system
  lets go of them (`ObjCBlock.CreateOwned`); `NSFileManager.Copy` and `NSURL.AddressOf`.
