using System.Net;

namespace Infrastructure;

public static class ImportError
{
    // Nunca exibir a mensagem do transporte ou do sistema de arquivos.
    public static string Describe(Exception error) => error switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.Unauthorized } =>
            "Autenticação recusada. Confira as credenciais da lista.",
        HttpRequestException { StatusCode: HttpStatusCode.Forbidden } =>
            "Acesso negado. Confira sua permissão com o provedor.",
        HttpRequestException { StatusCode: HttpStatusCode.NotFound } =>
            "Lista não encontrada. Confira o endereço.",
        HttpRequestException => "Falha ao obter a lista. Confira a conexão e o servidor.",
        OperationCanceledException => "Tempo de importação esgotado. Tente novamente.",
        UnauthorizedAccessException => "Sem permissão para ler o arquivo.",
        IOException => "Falha de leitura. Confira o arquivo ou a conexão.",
        _ => "Falha ao importar a lista."
    };
}
