using Microsoft.Extensions.DependencyInjection;
using Spectre.Console.Cli;
using System.Diagnostics.CodeAnalysis;

namespace GodotManager.Infrastructure;

internal sealed class TypeRegistrar : ITypeRegistrar
{
    private readonly IServiceCollection _services;

    public TypeRegistrar(IServiceCollection services)
    {
        _services = services;
    }

    public ITypeResolver Build()
    {
        return new TypeResolver(_services.BuildServiceProvider());
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "TrimMode=partial keeps every type registered here.")]
    public void Register(Type service, Type implementation)
    {
        _services.AddSingleton(service, implementation);
    }

    public void RegisterInstance(Type service, object implementation)
    {
        _services.AddSingleton(service, implementation);
    }

    public void RegisterLazy(Type service, Func<object> factory)
    {
        _services.AddSingleton(service, _ => factory());
    }
}

internal sealed class TypeResolver : ITypeResolver, IDisposable
{
    private readonly ServiceProvider _provider;

    public TypeResolver(ServiceProvider provider)
    {
        _provider = provider;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2067", Justification = "TrimMode=partial keeps every type resolved here.")]
    public object? Resolve(Type? type)
    {
        if (type is null) return null;
        return _provider.GetService(type) ?? ActivatorUtilities.CreateInstance(_provider, type);
    }

    public void Dispose()
    {
        _provider.Dispose();
    }
}
