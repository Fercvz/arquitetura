using Bohrer.Core.Finishes;

namespace Bohrer.Core.Tests;

public class LineCoverTests
{
    private const double Sliver = 0.05;

    // Os pedaços sempre cobrem a linha toda, sem buraco nem sobreposição.
    private static IReadOnlyList<LinePiece> Split(double length, params LineSpan[] spans)
    {
        var pieces = LineCover.Split(length, spans, Sliver);
        Assert.Equal(0, pieces[0].Start);
        Assert.Equal(length, pieces[^1].End);
        for (var i = 1; i < pieces.Count; i++)
            Assert.Equal(pieces[i - 1].End, pieces[i].Start);
        return pieces;
    }

    [Fact]
    public void Sem_parede_embaixo_vira_um_pedaco_sem_dono()
    {
        var piece = Assert.Single(Split(4));

        Assert.Equal(-1, piece.Span);
    }

    [Fact]
    public void Parede_que_cobre_quase_tudo_fica_com_a_linha_inteira()
    {
        var piece = Assert.Single(Split(4, new LineSpan(0.2, 4.1, 0)));

        Assert.Equal(0, piece.Span);
    }

    [Fact]
    public void Duas_paredes_em_sequencia_dividem_a_linha_na_juncao()
    {
        var pieces = Split(4.465, new LineSpan(-0.07, 2.5, 0), new LineSpan(2.5, 4.6, 0));

        Assert.Equal(2, pieces.Count);
        Assert.Equal((0, 2.5, 0), (pieces[0].Start, pieces[0].End, pieces[0].Span));
        Assert.Equal((2.5, 4.465, 1), (pieces[1].Start, pieces[1].End, pieces[1].Span));
    }

    [Fact]
    public void Fresta_entre_duas_paredes_nao_vira_buraco()
    {
        var pieces = Split(2.51, new LineSpan(0, 1.2, 0), new LineSpan(1.215, 2.51, 0));

        Assert.Equal(2, pieces.Count);
        Assert.DoesNotContain(pieces, piece => piece.Span == -1);
    }

    [Fact]
    public void Vao_largo_entre_paredes_fica_sem_dono()
    {
        var pieces = Split(2.57, new LineSpan(0, 1.2, 0), new LineSpan(1.31, 2.57, 0));

        Assert.Equal(new[] { 0, -1, 1 }, pieces.Select(piece => piece.Span));
        Assert.Equal(0.11, pieces[1].Length, 6);
    }

    [Fact]
    public void Onde_duas_paredes_se_sobrepoem_fica_a_mais_alinhada()
    {
        var pieces = Split(4, new LineSpan(0, 2.5, 0.05), new LineSpan(1.5, 3, 0.01));

        Assert.Equal(new[] { 0, 1, -1 }, pieces.Select(piece => piece.Span));
        Assert.Equal(1.5, pieces[0].End);
    }

    [Fact]
    public void Ponta_de_parede_de_milimetros_nao_vira_pedaco()
    {
        var pieces = Split(3, new LineSpan(-0.5, 0.01, 0), new LineSpan(1, 3, 0));

        Assert.Equal(new[] { -1, 1 }, pieces.Select(piece => piece.Span));
    }

    // Canto em L sob um trecho de 13 cm: a ponta de um drywall (0 a 9,5) e a face do outro (4,75 a 13).
    [Fact]
    public void Ponta_de_parede_e_face_da_outra_cobrem_o_canto()
    {
        var pieces = Split(0.13, new LineSpan(0, 0.095, 100), new LineSpan(0.0475, 0.13, 0.0475));

        Assert.DoesNotContain(pieces, piece => piece.Span < 0);
    }

    // O mesmo canto com a ponta começando um fio depois do início da linha: o fio sem parede não engole a linha.
    [Fact]
    public void Fio_sem_parede_no_comeco_nao_engole_a_linha()
    {
        var pieces = Split(0.13, new LineSpan(0.0001, 0.095, 100), new LineSpan(0.0475, 0.13, 0.0475));

        Assert.DoesNotContain(pieces, piece => piece.Span < 0);
    }

    [Fact]
    public void Linha_curta_sem_parede_continua_sem_dono()
    {
        var piece = Assert.Single(Split(0.03, new LineSpan(0.5, 1, 0)));

        Assert.Equal(-1, piece.Span);
    }

    // Ponta de 4 cm de uma parede entre um vão largo e outra parede: fica com a parede, não com o vão.
    [Fact]
    public void Ponta_curta_entre_vao_e_parede_fica_com_a_parede()
    {
        var pieces = Split(3, new LineSpan(1.5, 1.54, 100), new LineSpan(1.54, 3, 0));

        Assert.Equal(new[] { -1, 1 }, pieces.Select(piece => piece.Span));
        Assert.Equal(1.5, pieces[1].Start, 6);
    }
}
