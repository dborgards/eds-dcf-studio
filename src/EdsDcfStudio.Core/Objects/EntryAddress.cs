namespace EdsDcfStudio.Core.Objects;

/// <summary>The address of an object or sub-object.</summary>
/// <param name="Index">The index.</param>
/// <param name="SubIndex">The sub-index; <see langword="null"/> for the object itself.</param>
public readonly record struct EntryAddress(ushort Index, byte? SubIndex);
