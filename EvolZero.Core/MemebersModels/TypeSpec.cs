namespace EvolZero.Core.MemebersModels
{
	public readonly struct TypeSpec : IEquatable<TypeSpec>
	{
		public readonly TypeDesc Type;
		public readonly Qualifier[] Qualifiers;
		public readonly TypeSpec[] ConfiguredGenericParams;

		public bool QualifiersExists => Qualifiers.Length > 0;
		public bool PhysicalQualifiersExists => Qualifiers.Any(x => x.IsPhysical);
		public bool IsRef => QualifiersExists && (FisrtPhysicalQualifier is ReferenceQualifier);
		public bool IsOwner => QualifiersExists && Qualifiers[0] is OwnQualifier;
		public bool IsArray => QualifiersExists && (FisrtPhysicalQualifier is ArrayQualifier);
		public bool ArrayExists => Qualifiers.Any(x => x is ArrayQualifier);
		public Qualifier? FisrtPhysicalQualifier => Qualifiers.FirstOrDefault(x => x.IsPhysical);

		/// <summary>
		/// Определяет по требованиям квалификаторов, требуется ли явная инициализация
		/// значения этого типа (для массивов — инициализатор объекта).
		/// </summary>
		public bool RequiresInitialization()
		{
			foreach (var qualifier in Qualifiers)
			{
				switch (qualifier.InitializationRequirement)
				{
					case InitializationRequirement.Required:
						return true;
					case InitializationRequirement.NotRequired:
						return false;
					case InitializationRequirement.DependsOnNext:
						break;
				}
			}

			// Квалификаторы не наложили требование: базовые типы инициализации не требуют,
			// встроенные значения не-базовых типов требуют.
			return !Type.IsBaseType;
		}

		public TypeSpec()
		{
			throw new NotImplementedException();
		}

		public TypeSpec(TypeDesc type)
		{
			Type = type;
			Qualifiers = Array.Empty<Qualifier>();
			ConfiguredGenericParams = [];
		}

		public TypeSpec(TypeDesc type, Qualifier[] qualifiers)
		{
			Type = type;
			Qualifiers = qualifiers;
			ConfiguredGenericParams = [];
		}

		public TypeSpec(TypeDesc type, Qualifier[] qualifiers, TypeSpec[] configuredGenericParams)
		{
			Type = type;
			Qualifiers = qualifiers;
			ConfiguredGenericParams = configuredGenericParams;
		}

		public bool QualifiersEquals(Qualifier[] qualifiers)
		{
			return Qualifiers.Where(x => x.IsPhysical).SequenceEqual(qualifiers.Where(x => x.IsPhysical));
		}

		public bool QualifiersEquals(TypeSpec other)
		{
			return QualifiersEquals(other.Qualifiers);
		}

		public bool GenericEquals(TypeSpec other)
		{
			if (Type.HasGenericParams != other.Type.HasGenericParams || ConfiguredGenericParams.Length != other.ConfiguredGenericParams.Length)
				return false;

			for (int i = 0; i < other.ConfiguredGenericParams.Length; i++)
			{
				if (!other.ConfiguredGenericParams[i].Equals(ConfiguredGenericParams[i])) return false;
			}

			return true;
		}

		public bool Equals(TypeSpec other)
		{
			return Type == other.Type && QualifiersEquals(other) && GenericEquals(other);
		}

		public override bool Equals(object? obj)
		{
			return obj is TypeSpec && Equals((TypeSpec)obj);
		}

		public override int GetHashCode()
		{
			var hashCode = new HashCode();
			hashCode.Add(Type);

			if (Qualifiers != null)
			{
				foreach (var t in Qualifiers)
				{
					hashCode.Add(t);
				}
			}

			if (ConfiguredGenericParams != null)
			{
				foreach (var p in ConfiguredGenericParams)
				{
					hashCode.Add(p);
				}
			}

			return hashCode.ToHashCode();
		}

		public TypeSpec MakeNoOwn()
		{
			if (!IsOwner) return this;
			return new TypeSpec(Type, Qualifiers.Skip(1).ToArray(), ConfiguredGenericParams);
		}

		public TypeSpec MakeNoRef() => RemoveFirstPhysicalQualifier<ReferenceQualifier>();

		public TypeSpec MakeNoArray() => RemoveFirstPhysicalQualifier<ArrayQualifier>();

		private TypeSpec RemoveFirstPhysicalQualifier<TQualifier>() where TQualifier : Qualifier
		{
			if (Qualifiers is not { Length: > 0 })
				return this;

			int targetIndex = -1;

			for (int i = 0; i < Qualifiers.Length; i++)
			{
				if (!Qualifiers[i].IsPhysical) continue;
				if (Qualifiers[i] is not TQualifier) return this;

				targetIndex = i;
				break;
			}

			if (targetIndex < 0) return this;

			var result = new Qualifier[Qualifiers.Length - 1];
			Qualifiers.AsSpan(0, targetIndex).CopyTo(result);
			Qualifiers.AsSpan(targetIndex + 1).CopyTo(result.AsSpan(targetIndex));

			return new TypeSpec(Type, result, ConfiguredGenericParams);
		}

		public TypeSpec RemoveNotPhysicalQualifiers()
		{
			return new TypeSpec(Type, Qualifiers.Where(x => x.IsPhysical).ToArray(), ConfiguredGenericParams);
		}

		public string ToString(string separator)
		{
			if (!QualifiersExists) return Type?.Name ?? string.Empty;

			// Создаем список элементов с сохранением исходного индекса квалификатора
			var items = new List<(string Text, int OrigIndex)>();

			for (int i = 0; i < Qualifiers.Length; i++)
			{
				items.Add((Qualifiers[i].ToString()!, i));
			}

			// Добавляем тип в конец
			items.Add((Type.Name, -1));

			// Применяем правило перемещения для ArrayQualifier
			for (int i = 0; i < Qualifiers.Length; i++)
			{
				if (Qualifiers[i] is ArrayQualifier)
				{
					int currIndex = items.FindIndex(x => x.OrigIndex == i);

					// Если элемент не последний в списке (то есть перед ним/за ним есть другой квалификатор или тип)
					if (currIndex < items.Count - 1)
					{
						var item = items[currIndex];
						items.RemoveAt(currIndex);
						items.Insert(currIndex + 1, item); // перемещаем за следующий элемент
					}
				}
			}

			return string.Join(separator, items.Select(x => x.Text));
		}

		public override string ToString() => ToString(" ");
	}
}
