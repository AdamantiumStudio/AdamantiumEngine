using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;

namespace Adamantium.Multiverse
{
    public interface IUniverse : IAdamantiumApplication
    {
        EntityWorld EntityWorld { get; }

        /// <summary>
        /// What this universe has its own of, as opposed to what the whole process shares through <see cref="Container"/>.
        /// </summary>
        Satellites Satellites { get; }

        IReadOnlyList<UniverseOutput> Outputs { get; }
        
        UniverseOutput MainOutput { get; }

        /// <summary>Loads this universe's assets.</summary>
        AssetService Assets { get; }

        /// <summary>The devices it draws with.</summary>
        IGraphicsDeviceService GraphicsDeviceService { get; }

        /// <summary>Has the universe draw into <paramref name="context"/>, a window or a panel, and returns the
        /// output it draws through.</summary>
        UniverseOutput CreateOutputFromContext(object context);

        /// <summary>Takes away the output that draws into <paramref name="context"/>.</summary>
        void RemoveWindowByContext(object context);

        /// <summary>Draws the world where a debugger holds the universe's own thread, from another; whether it did.
        /// </summary>
        /// <param name="atBreakpointOrStep">Whether it is held at a breakpoint or a step: what moved so far is drawn where
        /// it is, else as the last frame placed it.</param>
        bool DrawAtBreakpoint(bool atBreakpointOrStep);

        /// <summary>An asset service that loads as the universe's own does, but keeps what it loads apart, so whoever
        /// made it unloads it alone.</summary>
        IAssetService CreateAssetService();

        public void InitializeUniverse();

        public void Submit();

        /// <summary>
        /// Runs a universe hosted by another platform on a thread of its own, at the pace its outputs are shown, instead of
        /// being driven by its host with <see cref="IAdamantiumApplication.RunOnce"/>.
        /// </summary>
        public void StartHostedLoop();

        /// <summary>Whether this universe runs its own loop (see <see cref="StartHostedLoop"/>).</summary>
        public bool RunsOwnLoop { get; }

        /// <summary>Holds the own loop between two frames, once the frame in progress is done, until
        /// <see cref="ResumeHostedLoop"/>.</summary>
        public void SuspendHostedLoop();

        /// <summary>Lets the loop held by <see cref="SuspendHostedLoop"/> go on.</summary>
        public void ResumeHostedLoop();

        /// <summary>How the own loop paces its frames; set from any thread.</summary>
        public FrameMode FrameMode { get; set; }

        /// <summary>The most frames the own loop runs a second; 0 for as many as its outputs show. Set from any thread.
        /// </summary>
        public UInt32 FrameLimit { get; set; }

        /// <summary>Asks for a frame of every output: what the world shows has changed. From any thread; under
        /// <see cref="Multiverse.FrameMode.OnDemand"/> the loop sleeps until something asks.</summary>
        public void Invalidate();

        /// <summary>Asks for a frame of <paramref name="output"/> alone: what changed is its own - its input, its size, its
        /// camera. From any thread.</summary>
        public void Invalidate(UniverseOutput output);

        /// <summary>Runs <paramref name="action"/> on the universe's thread before its next frame, then draws every output:
        /// how anything outside the loop changes the world, with no race against a frame. From any thread.</summary>
        public void Post(Action action);

        /// <summary>
        /// Stops the game while drawing goes on: no time passes for the services and no input reaches them. Set from
        /// any thread; the change takes effect with the next frame.
        /// </summary>
        public bool IsSimulationPaused { get; set; }

        /// <summary>
        /// The container the whole process shares.
        /// </summary>
        public IDependencyContainer Container { get; }

        /// <summary>
        /// Enables or disables fixed framerate
        /// </summary>
        public Boolean IsFixedTimeStep { get; set; }

        /// <summary>
        /// Seconds per frame at <see cref="DesiredFPS"/>.
        /// </summary>
        public Double TimeStep { get; }
        
        /// <summary>
        /// Desired number of frames per second
        /// </summary>
        UInt32 DesiredFPS { get; set; }

        /// <summary>Frames the universe has run a second, over the last second; 0 while it has drawn nothing for a second.
        /// </summary>
        Single Fps { get; }

        /// <summary>Frames per second the rendering could sustain, from <see cref="DrawTimeMs"/>.</summary>
        Single RenderFps { get; }

        /// <summary>CPU cost of one drawn frame, averaged over the last second.</summary>
        Double DrawTimeMs { get; }

        /// <summary>GPU time of one drawn frame, averaged over the last second.</summary>
        Double GpuTimeMs { get; }
        
        /// <summary>
        /// Condition on which the loop will be exited
        /// </summary>
        ShutDownMode ShutDownMode { get; set; }
        
        UniverseMode Mode { get; }
        
        /// <summary>
        /// Title of the universe to show in the window title bar
        /// </summary>
        String Title { get; set; }

        public event EventHandler Initialized;

        public event EventHandler FrameFinished;

        /// <summary>Raised on the own loop's thread for each frame that threw: the loop tries the next one.</summary>
        public event EventHandler<Exception> FrameFailed;

        /// <summary>
        /// Raised once per frame, before the update, when the frame's outputs are settled: added, removed and resized.
        /// </summary>
        public event EventHandler OutputsSettled;
    }
}