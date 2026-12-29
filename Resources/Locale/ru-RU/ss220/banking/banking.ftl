ent-BankServer = банковский сервер
    .desc = Обрабатывает счета и денежные переводы станции. При отключении всех серверов банковские операции приостанавливаются.
ent-ComputerBankAccounts = терминал банковских счетов
    .desc = Терминал управления счетами станции для уполномоченных сотрудников.
ent-BankServerMachineCircuitboard = плата банковского сервера
    .desc = Печатная плата банковского сервера.
ent-BankAccountsComputerCircuitboard = плата терминала банковских счетов
    .desc = Печатная плата терминала управления счетами.
ent-PaperBankAuditReport = банковский отчёт
    .desc = Распечатка журнала банковских операций.

bank-console-title = Банковская система станции
bank-online = Сервер доступен
bank-offline = Банковский сервер недоступен. Все операции приостановлены.
bank-offline-short = Банковский сервер недоступен
bank-refresh = Обновить
bank-tab-main = Главное меню
bank-tab-create = Создание счёта
bank-tab-audit = Журнал операций
bank-search = Поиск по номеру или имени
bank-find = Найти
bank-all-accounts = Все счета
bank-accounts-list = Счета станции
bank-history = История операций выбранного счёта
bank-previous = Назад
bank-next = Далее
bank-page-range = { $start }–{ $end } из { $total }
bank-transfer-heading = Перевод средств и управление счётом
bank-source = Выбранный счёт / отправитель
bank-target = Счёт получателя
bank-amount = Сумма
bank-transfer = Перевести
bank-freeze = Заморозить счёт
bank-unfreeze = Разморозить счёт
bank-create-description = Новый личный счёт создаётся с нулевым балансом.
bank-account-number = Номер счёта
bank-id-placeholder = 4–16 латинских букв или цифр
bank-account-name = Имя владельца
bank-name-placeholder = Имя владельца счёта
bank-pin = PIN-код
bank-clear = Очистить
bank-create = Создать счёт
bank-audit-description = Отчёт по счетам и операциям банка.
bank-print = Распечатать страницу журнала

bank-account-station = Общий счёт станции
bank-kind-station = Станция
bank-kind-department = Отдел
bank-kind-personal = Сотрудник
bank-active = Активен
bank-frozen = Заморожен
bank-account-row = { $id } | { $name } | { $kind } | { $balance } | { $state }

bank-operation-create = Создание
bank-operation-transfer = Перевод
bank-operation-freeze = Заморозка
bank-operation-unfreeze = Разморозка
bank-operation-print = Печать
bank-audit-entry = №{ $number } | { $time } | { $operation } | { $actor } | { $terminal } | { $source } → { $target } | { $amount }
bank-paper-heading = [color=#28486a]НАНОТРЕЙЗЕН | БАНКОВСКАЯ СЛУЖБА[/color]
    ОТЧЁТ ПО СЧЕТАМ
    Станция: { $station }
bank-paper-range = Записи № { $start }–{ $end } из { $total }
bank-paper-summary = { $kind }: { $count } сч. / { $balance } кр. / заблокировано: { $frozen }

bank-operation-success = Операция успешно завершена.
bank-invalid-account = Проверьте номер, имя владельца и PIN-код.
bank-duplicate-account = Такой номер счёта уже существует.
bank-account-limit = Достигнут лимит счетов станции.
bank-invalid-amount = Укажите положительную допустимую сумму.
bank-account-missing = Счёт не найден.
bank-same-account = Нельзя перевести средства на тот же счёт.
bank-account-frozen = Один из счетов заморожен.
bank-insufficient-funds = Недостаточно средств.
bank-balance-limit = Превышен допустимый баланс получателя.
bank-no-change = Состояние счёта уже соответствует запросу.
bank-invalid-operation = Операция недоступна.
bank-report-printed = Отчёт распечатан.
bank-operation-wait = Подождите перед следующей операцией.
bank-redeem = Погасить сертификат
bank-operation-redeem = Погашение сертификата
bank-certificate-missing = Возьмите банковский сертификат в активную руку.
bank-certificate-invalid = Сертификат недействителен или уже погашен.
bank-paper-account = { $name }
    Счёт { $id }    { $balance } кр.    { $state }
bank-table-id = Номер
bank-table-name = Владелец
bank-table-kind = Тип
bank-table-balance = Баланс
bank-table-status = Состояние
bank-account-balance-value = { $balance }
bank-console-denied = Нет доступа к терминалу или он не готов к работе.
bank-redeem-hint = Возьмите сертификат в активную руку и укажите счёт для зачисления.

bank-paper-balances = [color=#28486a]СВОДКА ПО СЧЕТАМ[/color]
bank-paper-accounts = [color=#28486a]СОСТОЯНИЕ СЧЕТОВ[/color]
bank-paper-operations = [color=#28486a]ЖУРНАЛ ОПЕРАЦИЙ[/color]
bank-paper-entry = №{ $number }   { $time }   { $operation }
    Отправитель: { $source }
    Получатель: { $target }
    Сумма: { $amount } кр.
    { $actor }, { $terminal }

bank-paper-cash = Наличные
bank-paper-certificate = Сертификат
bank-central-command = Центральное командование

bank-server-unanchored = Сервер необходимо закрепить на полу.
bank-server-no-power = Сервер не получает электропитание.
bank-server-broken = Сервер повреждён.
bank-server-no-station = Сервер находится вне сети станции.
bank-server-connected-station = Сервер подключён к банковской сети: { $station }.
bank-console-no-station = Терминал не подключён к сети станции.
bank-console-station = Банковская сеть: { $station }.

ent-PaperBankReceipt = банковский чек
    .desc = Подтверждение выполненной оплаты.
bank-payment-receipt = [color=#28486a]НАНОТРЕЙЗЕН[/color]
    БАНКОВСКИЙ ЧЕК №{ $number }
    { $station }
    Время: { $time }

    Плательщик: { $payer }
    Получатель: { $recipient }
    Счёт: { $account }

    ИТОГО: { $amount } кр.
    ОПЛАЧЕНО
