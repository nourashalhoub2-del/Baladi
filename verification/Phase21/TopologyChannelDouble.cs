using System.Reflection;

public class TopologyChannelDouble : DispatchProxy
{
    public List<IDictionary<string, object?>> RetryDeclarations { get; } = [];
    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method!.Name == "QueueDeclareAsync")
        {
            var parameters = method.GetParameters();
            var index = Array.FindIndex(parameters, p => p.Name == "arguments");
            if (index >= 0 && args![index] is IDictionary<string, object?> values
                && values.ContainsKey("x-message-ttl"))
                RetryDeclarations.Add(new Dictionary<string, object?>(values));
        }
        var result = method.ReturnType;
        if (result == typeof(Task)) return Task.CompletedTask;
        if (result.IsGenericType && result.GetGenericTypeDefinition() == typeof(Task<>))
        {
            var type = result.GetGenericArguments()[0];
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(type)
                .Invoke(null, [type.IsValueType ? Activator.CreateInstance(type) : null]);
        }
        throw new NotSupportedException(method.Name);
    }
}
