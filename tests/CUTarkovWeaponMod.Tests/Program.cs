using System;
using CUTarkovWeaponMod.Tests;

var root = RepoLayout.FindRoot();
Console.WriteLine("CUTarkovWeaponMod local regression tests (v3.0.0 / CUCoreLib 1.1)");
Console.WriteLine("repo: " + root);
Console.WriteLine();

var index = new SourceIndex(root);
var runner = new TestRunner();

PureLogicTests.Register(runner);
DefinitionValueTests.Register(runner);
WearableValueTests.Register(runner);
AmmoValueTests.Register(runner);
GunValueTests.Register(runner);
AttachmentValueTests.Register(runner);
RulesTests.Register(runner);
LocalizationCoverageTests.Register(runner);
SourceRules.Register(runner, index);

return runner.RunAll();
