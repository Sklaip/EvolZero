using EvolZero.Core.LogicModels.Expressions;

namespace EvolZero.Core.Services
{
	public interface IPlatformTypesProvider
	{
		ITypeRef PointerType { get; }
		ITypeRef IntType { get; }
		ITypeRef LongType { get; }
		ITypeRef MakeArray(ITypeRef typeRef, ulong size);
		ulong CalculateSize(ITypeRef typeRef);
	}
}
