namespace Adamantium.MVVM.Generators;

/// <summary>What the generator needs to emit a <c>[Bindable]</c> member; value-equatable, so the member regenerates only when
/// it changes.</summary>
internal sealed record BindableMemberInfo(
    string Namespace,
    string TypeKeyword,
    string TypeName,
    string FieldName,
    string PropertyName,
    string PropertyType,
    bool HasInpcBase,
    bool IsPartialProperty,
    bool Validates,
    bool Overridable,
    EquatableArray<string> AffectsProperties,
    EquatableArray<string> AffectsCommands,
    EquatableArray<string> ValidationAttributes,
    string HintName,
    string DescribedType,
    string PlainPropertyType,
    string ReflectedPropertyType,
    bool HostIsValueType,
    PropertyAccess Access,
    string Coerce,
    bool ComparesByReference,
    DiagnosticInfo Warning = null,
    DiagnosticInfo CoerceError = null,
    DiagnosticInfo ReferenceError = null);
