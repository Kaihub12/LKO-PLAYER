namespace Core.Domain;

// Mantém o contrato FormatException do importador sem mostrar mensagens privadas da exceção.
public enum EpgGuideProblem
{
    Address, Redirect, Protocol, InputLimit, Encoding, Xml, Compressed, EntryLimit,
    NoUsableProgrammes, NoProgrammesInPeriod
}

public static class EpgGuideProblems
{
    static readonly object Key = new();
    public static FormatException Error(EpgGuideProblem reason)
    {
        var error = new FormatException(Describe(reason));
        error.Data[Key] = reason;
        return error;
    }

    public static string? KnownMessage(Exception error) =>
        error.Data[Key] is EpgGuideProblem reason ? Describe(reason) : null;

    static string Describe(EpgGuideProblem reason) => reason switch
    {
        EpgGuideProblem.Address => "Endereço do guia inválido. Use HTTP ou HTTPS, sem credenciais embutidas ou fragmento.",
        EpgGuideProblem.Redirect => "O redirecionamento do guia foi recusado. Confira o endereço XMLTV final autorizado.",
        EpgGuideProblem.Protocol => "A fonte respondeu sem o guia solicitado. Confira a fonte XMLTV e tente novamente.",
        EpgGuideProblem.InputLimit => "O guia ultrapassou o limite de leitura. Use uma versão menor do XMLTV.",
        EpgGuideProblem.Encoding => "Codificação do guia não suportada. Use XMLTV simples ou GZIP.",
        EpgGuideProblem.Xml => "Não foi possível ler o XMLTV. Confira o formato do guia e seu tamanho descompactado.",
        EpgGuideProblem.Compressed => "O arquivo GZIP do guia é inválido. Obtenha uma nova cópia do XMLTV.",
        EpgGuideProblem.EntryLimit => "O guia excede o limite de registros. Use um XMLTV com menos canais ou dias.",
        EpgGuideProblem.NoUsableProgrammes => "O XMLTV não trouxe programas utilizáveis. Confira os canais, títulos e horários no guia.",
        EpgGuideProblem.NoProgrammesInPeriod => "O guia contém programas, mas nenhum no período aceito (de ontem aos próximos sete dias). Confira as datas do XMLTV.",
        _ => "Não foi possível validar o guia XMLTV."
    };
}
