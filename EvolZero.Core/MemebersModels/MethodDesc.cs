using EvolZero.Core.Services.Members;

namespace EvolZero.Core.MemebersModels
{
	public class MethodDesc : IFunctionalBlockDesc
	{
		public string Name {get; private set;}

		public Argument[] Arguments { get; private set; }

		public bool IsInfArgs { get; private set; }

		public bool IsUnsafe { get; private set; }

		public TypeSpec ReturnType { get; private set; }

		public TypeSpec? ImplicitArgument { get; private set; }

		public ICompileTimeFunction? CompileTimeImpl => null;

		public readonly AccessModifier Access;
		public readonly LifetimeDecl[] Lifetimes;

		public override string ToString()
		{
			return $"{ImplicitArgument!.ToString()} {Name}";
		}

		public MethodDesc(TypeSpec returnType, string name, Argument[] arguments, bool isInfArgs,
			AccessModifier access, LifetimeDecl[] lifetimes, TypeDesc declaringType, bool isUnsafe = false)
		{
			ReturnType = returnType;
			Name = name;
			Arguments = arguments;
			IsInfArgs = isInfArgs;
			Access = access;
			Lifetimes = lifetimes;
			ImplicitArgument = new TypeSpec(declaringType, [Qualifier.Reference]);
			IsUnsafe = isUnsafe;
		}
	}
}
