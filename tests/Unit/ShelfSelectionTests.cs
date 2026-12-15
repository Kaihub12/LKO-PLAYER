using Core.Domain;
using Xunit;

public sealed class ShelfSelectionTests
{
    [Fact] public void Alterna_origens_e_respeita_limite()
        => Assert.Equal(new[]{1,10,2,20,3},ShelfSelection.Merge(new[]{1,2,3},new[]{10,20,30},5));
    [Fact] public void Completa_vagas_de_origem_vazia()
        => Assert.Equal(new[]{1,2,3},ShelfSelection.Merge(new[]{1,2,3},System.Array.Empty<int>(),12));
    [Fact] public void Limite_zero_nao_retorna_itens()
        => Assert.Empty(ShelfSelection.Merge(new[]{1},new[]{2},0));
}
