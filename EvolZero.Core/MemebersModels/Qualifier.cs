using EvolZero.Core.Services;

namespace EvolZero.Core.MemebersModels
{
	/// <summary>
	/// Требование к явной инициализации значения, накладываемое квалификатором.
	/// </summary>
	public enum InitializationRequirement
	{
		/// <summary>Значение обязательно должно быть инициализировано.</summary>
		Required,

		/// <summary>Инициализация не требуется.</summary>
		NotRequired,

		/// <summary>Требование определяется следующими квалификаторами / базовым типом.</summary>
		DependsOnNext
	}

	public abstract class Qualifier
	{
		public static readonly Qualifier Reference = new ReferenceQualifier();
		public static readonly Qualifier Owner = new OwnQualifier();

		public abstract bool IsPhysical { get; }

		public abstract InitializationRequirement InitializationRequirement { get; }

		public abstract bool Equals(Qualifier? other);

		public override bool Equals(object? obj) => obj is Qualifier q && Equals(q);

		public abstract override int GetHashCode();

		public abstract ITypeRef GetTypeRef(IPlatformTypesProvider typesProvider, IEnumerable<Qualifier> nextQualifiers, ITypeRef baseType);
	}

	public sealed class ReferenceQualifier : Qualifier
	{
		public override bool IsPhysical => true;

		public override InitializationRequirement InitializationRequirement => InitializationRequirement.Required;

		public override ITypeRef GetTypeRef(IPlatformTypesProvider typesProvider, IEnumerable<Qualifier> nextQualifiers, ITypeRef baseType)
		{
			return typesProvider.PointerType;
		}

		public override bool Equals(Qualifier? other) => other is ReferenceQualifier;

		public override int GetHashCode() => typeof(ReferenceQualifier).GetHashCode();

		public override string ToString() => "ref";
	}

    public sealed class ArrayQualifier : Qualifier
    {
        public readonly ulong Size;

        public ArrayQualifier(ulong size)
        {
            Size = size;
        }

		public override bool IsPhysical => true;

		public override InitializationRequirement InitializationRequirement => InitializationRequirement.DependsOnNext;

		public override ITypeRef GetTypeRef(IPlatformTypesProvider typesProvider, IEnumerable<Qualifier> nextQualifiers, ITypeRef baseType)
        {
            var nextQualifer = nextQualifiers.FirstOrDefault();

            if (nextQualifer != null)
            {
                baseType = nextQualifer.GetTypeRef(typesProvider, nextQualifiers.Skip(1), baseType);
            }

            return typesProvider.MakeArray(baseType, Size);
        }

        public override bool Equals(Qualifier? other)
        {
            if (other is not ArrayQualifier arrayQualifier) return false;
            return Size == arrayQualifier.Size;
        }

        public override int GetHashCode() => typeof(ArrayQualifier).GetHashCode();

        public override string ToString() => $"[{Size}]";
    }

	public sealed class OwnQualifier : Qualifier
	{
		public override bool IsPhysical => false;

		public override InitializationRequirement InitializationRequirement => InitializationRequirement.DependsOnNext;

		public override bool Equals(Qualifier? other) => other == null || (other is OwnQualifier);

		public override int GetHashCode() => typeof(OwnQualifier).GetHashCode();

		public override ITypeRef GetTypeRef(IPlatformTypesProvider typesProvider, IEnumerable<Qualifier> nextQualifiers, ITypeRef baseType)
		{
			var nextQualifer = nextQualifiers.FirstOrDefault();

			if (nextQualifer != null)
			{
				return nextQualifer.GetTypeRef(typesProvider, nextQualifiers.Skip(1), baseType);
			}

			return baseType;
		}

		public override string ToString() => "own";
	}

}
