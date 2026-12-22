using EvolZero.Core.MemebersModels;
using System;
using System.Collections.Generic;
using System.Text;

namespace EvolZero.Core.LogicModels.Expressions
{
	public class CallMethodExpression : Expression
	{
		public readonly MethodDesc Method;
		public readonly Expression[] Arguments;
		public readonly Expression InstanceGetting;

		public CallMethodExpression(Expression instanceGetting, Expression[] arguments, MethodDesc method, PositionInSources pos) 
			: base(FillGenericsParams(instanceGetting.ResultTypeSpec, method.ReturnType), pos)
		{
			InstanceGetting = instanceGetting;
			Arguments = arguments;
			Method = method;
		}

		private static TypeSpec FillGenericsParams(TypeSpec parentType, TypeSpec source)
		{
			if (source.Type is not GenericParamDesc generic || parentType.ConfiguredGenericParams.Length == 0)
				return source;

			return parentType.ConfiguredGenericParams[generic.ParamIndex];
		}
	}

}
