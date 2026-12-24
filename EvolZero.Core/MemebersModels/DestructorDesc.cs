using EvolZero.Core.Services.Members;

namespace EvolZero.Core.MemebersModels
{
	public class DestructorDesc : IFunctionalBlockDesc
	{
		public Argument[] Arguments => [];

		public string Name { get; set; }

		public bool IsInfArgs => false;

		public bool IsUnsafe { get; private set; }

		public TypeSpec ReturnType => _voidType;

		public TypeSpec? ImplicitArgument { get; private set; }

		public ICompileTimeFunction? CompileTimeImpl => null;

		public readonly AccessModifier Access;
		private readonly TypeSpec _voidType;

		public override string ToString()
		{
			return $"{ImplicitArgument} dtor";
		}

		public DestructorDesc(AccessModifier access, TypeDesc declaringType, TypeSpec voidType, bool isUnsafe = false)
		{
			Access = access;
			_voidType = voidType;
			ImplicitArgument = new TypeSpec(declaringType, [Qualifier.Reference]);
			Name = "dtor";
			IsUnsafe = isUnsafe;
		}

	}
}
