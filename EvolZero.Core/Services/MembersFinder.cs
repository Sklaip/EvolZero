using EvolZero.Core.MemebersModels;

namespace EvolZero.Core.Services
{
	public class MembersFinder
	{
		private readonly MembersTable _membersTable;
		private HashSet<string> _namespaces = [];
		private HashSet<string> _usings = [];
		private TypeDesc? _currentClass = null;

		public TypeDesc VoidType { get; }
		public TypeDesc BoolType { get; }
		public TypeDesc ByteType { get; }
		public TypeDesc SByteType { get; }
		public TypeDesc ShortType { get; }
		public TypeDesc UShortType { get; }
		public TypeDesc IntType { get; }
		public TypeDesc UIntType { get; }
		public TypeDesc LongType { get; }
		public TypeDesc ULongType { get; }
		public TypeDesc FloatType { get; }
		public TypeDesc DoubleType { get; }

		public MembersFinder(MembersTable membersTable)
		{
			_membersTable = membersTable;

			VoidType = GetRequiredType("void");
			BoolType = GetRequiredType("bool");
			ByteType = GetRequiredType("byte");
			SByteType = GetRequiredType("sbyte");
			ShortType = GetRequiredType("short");
			UShortType = GetRequiredType("ushort");
			IntType = GetRequiredType("int");
			UIntType = GetRequiredType("uint");
			LongType = GetRequiredType("long");
			ULongType = GetRequiredType("ulong");
			FloatType = GetRequiredType("float");
			DoubleType = GetRequiredType("double");
		}

		private TypeDesc GetRequiredType(string name)
		{
			if (!_membersTable.Types.TryGetValue(name, out TypeDesc? type))
				throw new NotImplementedException();

			return type;
		}

		public void AddNamespace(string nameSpace)
		{
			_namespaces.Add(nameSpace);
		}

		public bool AddUsing(string nameSpace)
		{
			if (!_namespaces.Contains(nameSpace)) return false;
			_usings.Add(nameSpace);

			return true;
		}

		public void ClearUsings()
		{
			_usings.Clear();
		}

		public void SetCurrentType(TypeDesc? type)
		{
			_currentClass = type;
		}

		public void ClearCurrentType()
		{
			_currentClass = null;
		}

		public TypeDesc FindType(string name)
		{
			return TryFindType(name) ?? throw new NotImplementedException();
		}

		public TypeDesc? TryFindType(string name)
		{
			// сначала пытаемся найти сам тип
			var type = TryFindTypeByName(name);

			// если не нашли, то ищем среди дженериков текущего класса
			if (type == null && _currentClass != null)
			{
				type = TryFindTypeByName($"{_currentClass.Name}${name}");
			}

			return type;
		}

		private TypeDesc? TryFindTypeByName(string name)
		{
			if (_membersTable.Types.TryGetValue(name, out TypeDesc? typeDesc))
				return typeDesc;

			foreach (string nameSpace in _usings)
			{
				if (_membersTable.Types.TryGetValue($"{nameSpace}.{name}", out typeDesc))
					return typeDesc;
			}

			return null;
		}

		public FuncDesc[]? FindFunction(string name)
		{
			return FindFunction(_membersTable.Functions, name);
		}

		public MethodDesc[]? FindMethod(TypeDesc parentType, string name)
		{
			return FindFunction(parentType.Functions, name);
		}

		private T[]? FindFunction<T>(Dictionary<string, T[]> functionsList, string name)
		{
			if (!functionsList.TryGetValue(name, out T[]? functions))
			{
				return null;
			}

			return functions;
		}

		public IReadOnlyCollection<ConstructorDesc> FindConstructors(TypeDesc parentType)
		{
			return parentType.Constructors;
		}

		public IReadOnlyCollection<DestructorDesc> FindDesctructors(TypeDesc parentType)
		{
			return parentType.Destructors;
		}
	}
}
