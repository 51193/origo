using System;
using Origo.Core.Snd.Metadata;
using Origo.Testing;

var entity = new SndMetaFluentBuilder("hero")
    .SetData("hp", 100)
    .Build();

using var host = OrigoTestHost.CreateBuilder()
    .WithLevel("arena", [entity])
    .WithConsole()
    .BuildAndBootstrap();

var hero = host.ForegroundSession?.FindByName("hero")
    ?? throw new InvalidOperationException("Entity 'hero' was not mounted by OrigoTestHost.");

if (!hero.TryGetData<int>("hp", out var hp) || hp != 100)
    throw new InvalidOperationException($"Expected hp=100, got {hp}.");

host.SubmitConsoleCommand("help");
if (host.ConsoleOutput is null || host.ConsoleOutput.SnapshotLines().Count == 0)
    throw new InvalidOperationException("OrigoTestHost console command produced no output.");

Console.WriteLine("TESTING_PACKAGE_CONSUMER_OK");
return 0;
