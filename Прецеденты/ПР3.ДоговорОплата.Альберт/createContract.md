# Операции ПР3

Вход через JilliBilli.Execute(userId, action, args). Примеры имён action совпадают с кодом программы.

| action | args | Условия и результат | Основные вызовы |
|---|---|---|---|
| getApplication | ID заявки | Проверить доступ и показать заявку. | DealStorage.Get |
| draft | ID заявки | Создать проект либо открыть свой существующий. | ContractAdapterDemo.CreateDraft |
| open | ID договора | Открыть черновик на подтверждение. | ContractAdapterDemo.Open |
| confirm / decline | ID договора | Сохранить решение текущей стороны по редакции. | ContractAdapterDemo.Confirm / Decline |
| revise | ID договора, плата, ставка | Новая редакция с повторным подтверждением. | ContractAdapterDemo.Revise |
| cancel | ID договора | Аннулировать проект. | ContractAdapterDemo.Cancel |
| finalize | ID договора | Оформить договор и сдать объект. | ContractAdapterDemo.FinalizeContract, Housing.Rent |

Ответ содержит Success, Message, Data, Classes. Для отказа Success=false, Data=null. Список Classes собирает ExecutionTrace и включает только классы, к которым обращалась команда. Успех чтения может вернуть пустой массив, который интерфейс показывает сообщением «Ничего не найдено».

Два логических хранилища сохраняются общим снимком JsonStateStore. Ошибка проверки откатывает несохранённые изменения. При ошибке записи файла интерфейс показывает сообщение о невозможности продолжения. Запуск второй копии с тем же файлом данных заблокирован.
