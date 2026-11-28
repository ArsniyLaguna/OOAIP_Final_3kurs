using SpaceBattle.CodeGeneration;
using Xunit;

namespace SpaceBattle.Tests;

public interface IParentAction { void Notify(string value); }
public interface ISampleAction : IParentAction { int Add(int a, int b); string Echo(string value); }
public interface IUnsupported { void Change(ref int value); }
public interface IProperty { int Value { get; } }

public class RuntimeAdapterTests
{
    [Fact]
    public void GeneratedAdapterForwardsArgumentsResultsAndInheritedMethods()
    {
        string? received = null;
        var adapter = AdapterFactory.Create<ISampleAction>((name, args) => name switch
        {
            "Add" => (int)args[0]! + (int)args[1]!,
            "Echo" => args[0],
            "Notify" => received = (string)args[0]!,
            _ => throw new InvalidOperationException()
        });
        Assert.Equal(7, adapter.Add(3, 4));
        Assert.Equal("hello", adapter.Echo("hello"));
        adapter.Notify("ready");
        Assert.Equal("ready", received);
    }

    [Fact]
    public void GeneratedTypeIsCachedButInstancesKeepTheirOwnHandlers()
    {
        var a = AdapterFactory.Create<ISampleAction>((_, _) => 1);
        var b = AdapterFactory.Create<ISampleAction>((_, _) => 2);
        Assert.Same(a.GetType(), b.GetType());
        Assert.Equal(1, a.Add(0, 0));
        Assert.Equal(2, b.Add(0, 0));
    }

    [Fact]
    public void RejectsUnsupportedContractsAndNullHandler()
    {
        Assert.Throws<ArgumentNullException>(() => AdapterFactory.Create<ISampleAction>(null!));
        Assert.Throws<ArgumentException>(() => AdapterFactory.Create<string>((_, _) => null));
        Assert.Throws<NotSupportedException>(() => AdapterFactory.Create<IUnsupported>((_, _) => null));
        Assert.Throws<NotSupportedException>(() => AdapterFactory.Create<IProperty>((_, _) => null));
    }
}
