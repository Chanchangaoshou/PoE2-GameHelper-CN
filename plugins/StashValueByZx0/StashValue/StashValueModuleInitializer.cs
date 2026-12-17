using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace StashValue;

public static class StashValueModuleInitializer
{
	[ModuleInitializer]
	public static void Initialize()
	{
		AppDomain.CurrentDomain.AssemblyResolve += (object? sender, ResolveEventArgs args) =>
		{
			string name = new AssemblyName(args.Name).Name;
			return (name == "GameHelper" || name == "GameHelper.App") ? AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault((Assembly a) => a.GetName().Name == "GameHelper" || a.GetName().Name == "GameHelper.App") : null;
		};
	}
}
