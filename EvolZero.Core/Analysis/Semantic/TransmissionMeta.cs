namespace EvolZero.Core.Analysis.Semantic
{
	public record TransmissionMeta
	{
		public VarMeta? Value { get; }
		public Lifetime? Lifetime { get; }

		public TransmissionMeta(VarMeta? value)
		{
			Value = value;
		}

		public TransmissionMeta(Lifetime? lifetime)
		{
			Lifetime = lifetime;
		}

		public TransmissionMeta() { }

		public bool IsNull => Value == null && Lifetime == null;

		public Lifetime? GetRealLifetime() => Value?.Lifetime ?? Lifetime;
	}
}
