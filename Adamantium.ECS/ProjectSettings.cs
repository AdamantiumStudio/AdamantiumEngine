using System;
using System.ComponentModel;
using System.IO;
using System.Xml;
using System.Xml.Serialization;
using Adamantium.ECS.Physics;

namespace Adamantium.ECS;

/// <summary>A game project's settings (<c>.asettings</c>), a section for each part of the game - its physics and its
/// graphics - as a game's settings are. The project names its file; a game takes each section as it starts. A file of
/// the physics alone (<c>.aphysics</c>, as projects kept before) is read as the settings with that physics.</summary>
[XmlRoot("ProjectSettings")]
public sealed class ProjectSettings
{
    public const string Extension = ".asettings";

    /// <summary>The version this engine writes; a file of a later one is refused.</summary>
    public const int CurrentVersion = 1;

    private const string What = "a project's settings";
    private static readonly XmlSerializer Serializer = new(typeof(ProjectSettings));

    /// <summary>The version the file was read at; a file is always written at <see cref="CurrentVersion"/>.</summary>
    [XmlIgnore]
    public int Version { get; set; } = CurrentVersion;

    [XmlAttribute("Version"), EditorBrowsable(EditorBrowsableState.Never)]
    public int WrittenVersion
    {
        get => CurrentVersion;
        set => Version = value;
    }

    /// <summary>The game's physics: its layers, gravity and how the solver steps.</summary>
    [XmlElement("Physics")]
    public ProjectPhysics Physics { get; set; } = new();

    /// <summary>The game's graphics: water drops on the camera's lens.</summary>
    [XmlElement("Graphics")]
    public ProjectGraphics Graphics { get; set; } = new();

    /// <summary>Whether this settings was read from a file of the physics alone, as projects kept before: written, it
    /// is the settings with its sections.</summary>
    [XmlIgnore]
    public bool ReadFromPhysicsAlone { get; private set; }

    /// <summary>The project's settings in the file at <paramref name="path"/>; see <see cref="Read(Stream)"/>.</summary>
    public static ProjectSettings Read(string path)
    {
        using var stream = File.OpenRead(path);
        return Read(stream);
    }

    /// <summary>The project's settings in <paramref name="stream"/>, or a file of the physics alone as its physics;
    /// throws <see cref="PhysicsFileException"/> for a file that is neither, of a later version, or with physics
    /// <see cref="ProjectPhysics.Read(Stream)"/> refuses.</summary>
    public static ProjectSettings Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var held = new MemoryStream();
        stream.CopyTo(held);
        held.Position = 0;
        if (RootOf(held) == "ProjectPhysics")
        {
            held.Position = 0;
            return new ProjectSettings { Physics = ProjectPhysics.Read(held), ReadFromPhysicsAlone = true };
        }

        held.Position = 0;
        var settings = PhysicsXml.Read<ProjectSettings>(Serializer, held, What);
        if (settings.Version > CurrentVersion)
            throw PhysicsFileException.LaterVersion("The project's settings", settings.Version, CurrentVersion);

        settings.Physics ??= new ProjectPhysics();
        settings.Graphics ??= new ProjectGraphics();
        if (settings.Physics.Version > ProjectPhysics.CurrentVersion)
            throw PhysicsFileException.LaterVersion("The project's physics", settings.Physics.Version,
                ProjectPhysics.CurrentVersion);

        if (settings.Physics.FindProblem() is { } problem)
            throw problem;

        return settings;
    }

    /// <summary>Writes the project's settings to <paramref name="path"/>, whole or not at all; throws
    /// <see cref="InvalidOperationException"/> for physics <see cref="Read(Stream)"/> would refuse.</summary>
    public void Write(string path)
    {
        ThrowIfUnreadable();
        PhysicsXml.Write(Serializer, this, path);
    }

    /// <summary>Writes the project's settings to <paramref name="stream"/>; see <see cref="Write(string)"/>.</summary>
    public void Write(Stream stream)
    {
        ThrowIfUnreadable();
        PhysicsXml.Write(Serializer, this, stream);
    }

    private void ThrowIfUnreadable()
    {
        ArgumentNullException.ThrowIfNull(Physics);
        ArgumentNullException.ThrowIfNull(Graphics);
        // The reason goes inside, as a value an application says in its own language.
        if (Physics.FindProblem() is { } problem)
            throw new InvalidOperationException(problem.Message, problem);
    }

    // The name of the file's root element; null for XML too damaged to have one, which the reading then refuses.
    private static string RootOf(Stream stream)
    {
        try
        {
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CloseInput = false
            });
            return reader.MoveToContent() == XmlNodeType.Element ? reader.LocalName : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }
}
