namespace Ktv.Core.Catalog;

/// <summary>Не найдено (→ 404).</summary>
public sealed class KtvNotFoundException(string message) : Exception(message);

/// <summary>Неверный запрос (→ 400).</summary>
public sealed class KtvBadRequestException(string message) : Exception(message);

/// <summary>Нужен вход / токен недействителен (→ 401).</summary>
public sealed class KtvUnauthorizedException(string message) : Exception(message);
