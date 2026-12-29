using System;
using System.Collections.Generic;
using System.Reflection;

namespace Jellyfin.Plugin.OldTVSubtitles.Tests;

/// <summary>
/// Stands in for one of Jellyfin's large interfaces. Only the methods given do something, any other call fails.
/// </summary>
public class Fake : DispatchProxy
{
    private Dictionary<string, Func<object?[], object?>> _methods = [];

    public static T Of<T>(params (string Method, Func<object?[], object?> Body)[] methods)
        where T : class
    {
        var proxy = Create<T, Fake>();
        foreach (var (method, body) in methods)
        {
            ((Fake)(object)proxy)._methods.Add(method, body);
        }

        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        return _methods.TryGetValue(targetMethod!.Name, out var body)
            ? body(args!)
            : throw new NotSupportedException($"{targetMethod.DeclaringType}.{targetMethod.Name} was not expected.");
    }
}
