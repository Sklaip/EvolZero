using EvolZero.Core.Services.Members;
using System;
using System.Collections.Generic;
using System.Text;

namespace EvolZero.Core.MemebersModels
{
	public class ConstructorDesc : IFunctionalBlockDesc
	{
		public Argument[] Arguments { get; private set; }

		public string Name { get; private set; }

		public bool IsInfArgs => false;

		public bool IsUnsafe { get; private set; }

		public TypeSpec ReturnType => _voidType;

		public TypeSpec? ImplicitArgument { get; private set; }

		public ICompileTimeFunction? CompileTimeImpl => null;

		public readonly AccessModifier Access;
		public readonly LifetimeDecl[] Lifetimes;
		private readonly TypeSpec _voidType;

		public override string ToString()
		{
			return $"{ImplicitArgument} ctor";
		}
		public ConstructorDesc(Argument[] arguments, AccessModifier access, LifetimeDecl[] lifetimes, TypeDesc declaringType, TypeSpec voidType, bool isUnsafe = false)
		{
			Arguments = arguments;
			Access = access;
			Lifetimes = lifetimes;
			_voidType = voidType;
			ImplicitArgument = new TypeSpec(declaringType, [Qualifier.Reference]);
			Name = "ctor";
			IsUnsafe = isUnsafe;
		}

	}
}
