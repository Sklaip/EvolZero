using System;
using System.Collections.Generic;
using System.Text;

namespace EvolZero.Core.MemebersModels
{
	public class TypeDesc
	{
		public readonly string Name;
		public readonly Dictionary<string, VariableDesc> Variables;
		public readonly Dictionary<string, MethodDesc[]> Functions;
		public readonly List<ConstructorDesc> Constructors;
		public readonly List<DestructorDesc> Destructors;
		public readonly List<TypeDesc> InheritedTypes = [];
		public readonly List<TypeDesc> CanExpandedTo = [];
		public readonly List<GenericParamDesc> GenericParams;

		public readonly bool IsBaseType = false;

		/// <summary>
		/// Простой тип: не содержит владеющих ссылок (refo) и встроенных не-Simple типов.
		/// Вычисляется после построения таблицы типов через MembersTable.ComputeSimpleTypes().
		/// </summary>
		public bool IsSimple = false;

		public bool HasGenericParams { get => GenericParams.Count > 0; }

		public TypeDesc(string name, Dictionary<string, VariableDesc> variables, Dictionary<string, MethodDesc[]> functions, 
			List<ConstructorDesc> constructors, List<DestructorDesc> destructors, List<GenericParamDesc> genericParams)
		{
			Name = name;
			Variables = variables;
			Functions = functions;
			Constructors = constructors;
			Destructors = destructors;
			GenericParams = genericParams;
		}

		public TypeDesc(string name)
		{
			Name = name;
			Variables = [];
			Functions = [];
			Constructors = [];
			Destructors = [];
			GenericParams = [];
			IsBaseType = true;
			IsSimple = true;
		}
	}
}
