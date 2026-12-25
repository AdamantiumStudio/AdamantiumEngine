### Added

- `IGraphicsDevice.DeviceMemoryBytes` and `DeviceMemoryBudgetBytes`: the graphics card's memory the process
  holds and how much of it the system lets it hold. On Vulkan both come from the driver (`VK_EXT_memory_budget`,
  asked for when the card has it) and count what the driver takes for itself too; without it the first is what the
  engine allocated and the second is 0. On Metal they are the device's allocated size and its recommended working set.
- `ProcessMemory.Bytes` and `ProcessMemory.ManagedBytes`: the machine's memory the process holds, and how much of it
  its managed objects take.
