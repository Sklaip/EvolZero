using EvolZero.Core.LogicModels.Expressions;
using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.Services.Members
{
	public class SizeofFunction : ICompileTimeFunction
	{
		private readonly IPlatformTypesProvider _platformTypesProvider;
		private readonly MembersRefsManager _refsManager;
		private readonly TypeSpec _ulongType;

		public SizeofFunction(IPlatformTypesProvider platformTypesProvider, MembersRefsManager refsManager, TypeSpec ulongType)
		{
			_platformTypesProvider = platformTypesProvider;
			_refsManager = refsManager;
			_ulongType = ulongType;
		}

		public Expression Compile(IEnumerable<Expression> input, TypeSpec[]? configuredGenericsParams)
		{
			var expr = (TypeAccessExpression)input.First();

			var typeRef = _refsManager.GetTypeRef(expr.AccessedType, configuredGenericsParams);
			ulong size = _platformTypesProvider.CalculateSize(typeRef);

			return new NumConstExpression(_ulongType, BaseTypes.ULong, size, expr.Pos);
		}

		public bool ValidateCall(IEnumerable<Expression> input)
		{
			if (input.Count() != 1) return false;
			return input.FirstOrDefault() is TypeAccessExpression;
		}
	}
}
