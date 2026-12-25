using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace Origo.Testing.Tests;

public class TestingArchitectureGuardrailTests
{
    [Fact]
    public void OrigoTesting_DoesNotReferenceKernelGodotOrTestRunners()
    {
        var referenced = typeof(OrigoTestHost).Assembly
            .GetReferencedAssemblies()
            .Select(a => a.Name ?? string.Empty)
            .ToArray();

        Assert.DoesNotContain(referenced, name => name.Equals("Origo.Core.Kernel", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referenced, name => name.Equals("Origo.GodotAdapter", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referenced, name => name.StartsWith("Godot", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referenced, name => name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void OrigoTesting_PrivateFields_UseLeadingUnderscoreCamelCase()
    {
        var violations = new List<string>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        foreach (var type in typeof(OrigoTestHost).Assembly.GetTypes())
        {
            if (type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
                continue;

            foreach (var field in type.GetFields(flags))
            {
                if (!field.IsPrivate || field.IsLiteral)
                    continue;
                if (field.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
                    continue;
                if (field.Name.StartsWith('<'))
                    continue;

                if (field.Name.Length < 2 || field.Name[0] != '_' || !char.IsLower(field.Name[1]))
                    violations.Add($"{type.FullName}.{field.Name}");
            }
        }

        Assert.Empty(violations);
    }
}
