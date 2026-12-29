using System.Reflection;

namespace ScheduleApp.Components.Tests.Fixtures;

/// <summary>A use case answered without a server: what it's asked for is the answer of its kind it was given; a list it wasn't given is empty.</summary>
public class StandInServer : DispatchProxy
{
    private object[] _answers = [];

    /// <param name="answers">What it has, one a kind: an array for a list.</param>
    public static T Of<T>(params object[] answers)
        where T : class
    {
        var server = Create<T, StandInServer>();
        ((StandInServer)(object)server)._answers = answers;
        return server;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.ReturnType is not { IsGenericType: true } task)
        {
            throw new NotSupportedException($"{targetMethod?.Name} answers nothing.");
        }

        var kind = task.GenericTypeArguments[0];
        var answer = _answers.FirstOrDefault(kind.IsInstanceOfType)
            ?? (kind.IsGenericType && kind.GetGenericTypeDefinition() == typeof(IReadOnlyList<>)
                ? Array.CreateInstance(kind.GenericTypeArguments[0], 0)
                : throw new NotSupportedException($"{targetMethod.Name} was given no answer."));
        return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(kind).Invoke(null, [answer]);
    }
}
