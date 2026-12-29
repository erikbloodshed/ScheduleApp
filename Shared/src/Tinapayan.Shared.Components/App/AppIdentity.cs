namespace Tinapayan.Shared.Components.App;

/// <summary>Which app this is, for what the shared components say of it.</summary>
/// <param name="Name">The app's name.</param>
/// <param name="UnsavedChanges">What Windows shows beside the app while it keeps a sign-out, a shutdown or an install waiting for a form with changes.</param>
public sealed record AppIdentity(string Name, string UnsavedChanges);
