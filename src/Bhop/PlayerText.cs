namespace SharpTimer.Bhop;

// Player-facing Russian text; machine states and detailed reasons stay in logs.
public static class PlayerText
{
    public static string Style(int style)=>style switch {0=>"Авто",2=>"Боком",9=>"Полубоком",_=>"Неизвестный стиль"};
    public static string Delivery(string state)=>state switch {
        "pending_local" or "pending_content_check"=>"Проверяем результат…",
        "queued"=>"Результат сохранён локально и ожидает записи в таблицу",
        "delivery_pending"=>"Запись в таблицу задерживается; результат остаётся в очереди",
        "committed"=>"Результат записан в таблицу",
        _ when state.StartsWith("rejected")=>"Результат вне зачёта: правила попытки не подтверждены",
        _=>"Не удалось подтвердить сохранение результата. Администрация уведомлена"
    };
    public static string Replay(string state)=>state switch {
        "missing"=>"файл не найден", "incompatible"=>"несовместимая версия записи",
        "pending"=>"запись ещё готовится",_=>"недоступен; попробуйте позже"
    };
}
