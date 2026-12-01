using EvolZero.Core.LogicModels.Expressions;

namespace EvolZero.Core.Analysis.Semantic
{
	public record TransmissionMeta
	{
		public record MetaAndExpr(VarMeta Meta, Expression expr);
		public MetaAndExpr? Value { get; }
		public Lifetime? Lifetime { get; }

		public TransmissionMeta(ValueMeta? value)
		{
			if (value?.VarData == null) return;
			Value = new MetaAndExpr(value.VarData, value.Expr);
		}

		public TransmissionMeta(VarMeta? meta, Expression? expr)
		{
			if (meta == null) return;
			if (expr == null) throw new NotImplementedException();

			Value = new(meta, expr);
		}

		public TransmissionMeta(Lifetime? lifetime)
		{
			Lifetime = lifetime;
		}

		public TransmissionMeta() { }

		public bool IsNull => Value == null && Lifetime == null;

		public Lifetime? GetRealLifetime() => Value?.Meta.Lifetime ?? Lifetime;
	}
}
