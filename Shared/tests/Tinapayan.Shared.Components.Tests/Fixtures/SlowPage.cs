using Microsoft.JSInterop;

namespace Tinapayan.Shared.Components.Tests.Fixtures;

// BL0016 asks for every JS interop call to be inside a try: these are the page, standing in for app.js, not calls to it.
#pragma warning disable BL0016

/// <summary>What app.js hands back for a registration: an object whose dispose() undoes it.</summary>
public sealed class Registration : IJSObjectReference
{
    private readonly TaskCompletionSource _letGo = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completes once the reference has been let go of, after whatever was called on it.</summary>
    public Task LetGo => _letGo.Task;

    /// <summary>What was called on it, in order.</summary>
    public List<string> Calls { get; } = [];

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => Record<TValue>(identifier);

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => Record<TValue>(identifier);

    public ValueTask DisposeAsync()
    {
        _letGo.TrySetResult();
        return ValueTask.CompletedTask;
    }

    private ValueTask<TValue> Record<TValue>(string identifier)
    {
        Calls.Add(identifier);
        return ValueTask.FromResult(default(TValue)!);
    }
}

/// <summary>The page, slow to answer one call, <paramref name="slowCall"/>: it answers when the test says.</summary>
public sealed class SlowPage(string slowCall) : IJSRuntime
{
    /// <summary>What the page has been asked, in order.</summary>
    public List<string> Asked { get; } = [];

    public TaskCompletionSource<IJSObjectReference> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => AskAsync<TValue>(identifier);

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => AskAsync<TValue>(identifier);

    private async ValueTask<TValue> AskAsync<TValue>(string identifier)
    {
        Asked.Add(identifier);
        return identifier == slowCall ? (TValue)await Answer.Task : default!;
    }
}
