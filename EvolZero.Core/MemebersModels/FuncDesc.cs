using EvolZero.Core.Services.Members;

namespace EvolZero.Core.MemebersModels
{
	public class FuncDesc : IFunctionalBlockDesc
	{
		public TypeSpec ReturnType { get; private set; }
		public string Name { get; private set; }
		public Argument[] Arguments { get; private set; }
		public bool IsInfArgs { get; private set; }

		public bool IsUnsafe { get; private set; }

		public TypeSpec? ImplicitArgument => null;

		public readonly AccessModifier Access;
		public readonly LifetimeDecl[] Lifetimes;
		public ICompileTimeFunction? CompileTimeImpl { get; private set; }

		public override string ToString()
		{
			return Name;
		}


		public FuncDesc(TypeSpec returnType, string name, Argument[] arguments, bool isInfArgs,
			AccessModifier access, LifetimeDecl[] lifetimes, bool isUnsafe = false, ICompileTimeFunction? compileTime = null)
		{
			ReturnType = returnType;
			Name = name;
			Arguments = arguments;
			IsInfArgs = isInfArgs;
			Access = access;
			Lifetimes = lifetimes;
			IsUnsafe = isUnsafe;
			CompileTimeImpl = compileTime;
		}

	}
}
