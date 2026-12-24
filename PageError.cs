using CefSharp;

namespace BlatmetroBrowser;

internal sealed record PageError(string Code, string Title, string Description, bool Security = false)
{
    internal static PageError? FromHttp(int status) => status switch
    {
        403 => new("HTTP 403", "Доступ запрещён",
            "Сайт не разрешил открыть страницу. Проверьте, вошли ли вы в нужную учётную запись."),
        404 => new("HTTP 404", "Страница не найдена",
            "Возможно, страница переехала или была удалена. Проверьте адрес."),
        500 => new("HTTP 500", "Внутренняя ошибка сервера",
            "Сайт не смог обработать запрос. Попробуйте открыть страницу позже."),
        502 => new("HTTP 502", "Ошибка шлюза",
            "Сервер получил неверный ответ от другого сервера. Повторите попытку через несколько минут."),
        503 => new("HTTP 503", "Сервис временно недоступен",
            "Возможно, сайт перегружен или на нём идут технические работы. Попробуйте позже."),
        _ => null
    };

    internal static PageError? FromNetwork(CefErrorCode error)
    {
        var nativeCode = "ERR_" + System.Text.Json.JsonNamingPolicy.SnakeCaseUpper.ConvertName(error.ToString());
        return error switch
        {
            CefErrorCode.Aborted or CefErrorCode.None => null,
            CefErrorCode.InternetDisconnected => new("ERR_INTERNET_DISCONNECTED", "Отсутствует подключение к интернету",
                "Проверьте сетевой кабель или подключение к Wi-Fi и повторите попытку."),
            CefErrorCode.TimedOut or CefErrorCode.ConnectionTimedOut => new("ERR_TIMED_OUT", "Время ожидания ответа сервера истекло",
                "Сервер не успел ответить. Проверьте соединение или попробуйте позже."),
            CefErrorCode.NameNotResolved => new("ERR_NAME_NOT_RESOLVED", "Не удалось найти IP-адрес сайта",
                "DNS не смог определить IP-адрес сайта. Проверьте написание домена и подключение к сети."),
            CefErrorCode.ConnectionRefused => new("ERR_CONNECTION_REFUSED", "Сервер отклонил соединение",
                "Проверьте адрес и порт. Возможно, сервис временно не принимает подключения."),
            CefErrorCode.CertCommonNameInvalid => new("ERR_CERT_COMMON_NAME_INVALID", "Имя сайта не совпадает с именем в сертификате",
                "Имя в сертификате не совпадает с адресом сайта. Соединение заблокировано. Не вводите пароли или платёжные данные.", true),
            _ when (int)error is <= -200 and > -300 || nativeCode.StartsWith("ERR_CERT_", StringComparison.Ordinal) =>
                new(nativeCode, "Сертификат сайта недействителен",
                    "Подлинность сайта не подтверждена. Соединение заблокировано. Проверьте адрес, дату и время на устройстве.", true),
            _ when nativeCode.StartsWith("ERR_SSL_", StringComparison.Ordinal) ||
                   nativeCode.StartsWith("ERR_TLS_", StringComparison.Ordinal) =>
                new("ERR_SSL_HANDSHAKE_FAILED", "Не удалось установить защищённое соединение",
                    "Возникла ошибка при согласовании параметров TLS. Соединение заблокировано. Не отправляйте сайту личные данные.", true),
            _ => new(nativeCode, "Не удалось открыть страницу",
                "Проверьте адрес и подключение к сети. Если проблема повторяется, обратитесь к владельцу сайта.")
        };
    }
}
