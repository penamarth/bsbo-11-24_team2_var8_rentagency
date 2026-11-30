using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace JiliByliApp
{
    internal static class Program
    {
        private static string Read(string prompt)
        {
            Console.Write(prompt+": ");var s=Console.ReadLine();if(s==null)throw new OperationCanceledException();return s.Trim();
        }
        private static int Id(string prompt)
        {
            for(;;){int n;if(Int32.TryParse(Read(prompt),out n))return n;Console.WriteLine("Введите целый ID.");}
        }
        private static string Money(string prompt, bool optional)
        {
            for(;;){var s=Read(prompt).Replace(',','.');decimal n;
                if(optional&&s=="")return Decimal.MaxValue.ToString(CultureInfo.InvariantCulture);
                if(Decimal.TryParse(s,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)&&n>=0)return n.ToString(CultureInfo.InvariantCulture);
                Console.WriteLine("Введите неотрицательную сумму, например 45000.");}
        }
        private static void Show(string json)
        {
            // Форматирование JSON сохраняет экранирование и строки без изменений.
            var b=new StringBuilder();int depth=0;bool quoted=false,escape=false;
            foreach(char c in json)
            {
                if(quoted){b.Append(c);if(escape)escape=false;else if(c=='\\')escape=true;else if(c=='"')quoted=false;continue;}
                if(c=='"'){quoted=true;b.Append(c);}
                else if(c=='{'||c=='['){b.Append(c);depth++;b.AppendLine();b.Append(' ',depth*2);}
                else if(c=='}'||c==']'){depth--;b.AppendLine();b.Append(' ',depth*2);b.Append(c);}
                else if(c==','){b.Append(c);b.AppendLine();b.Append(' ',depth*2);}
                else if(c==':')b.Append(": ");else b.Append(c);
            }
            Console.WriteLine(b.ToString());
        }
        private static int Choice(string prompt, params int[] allowed)
        {
            for(;;){int id=Id(prompt);if(Array.IndexOf(allowed,id)>=0)return id;Console.WriteLine("Выберите один из указанных ID.");}
        }
        private static string Date(string prompt)
        {
            for(;;){var value=Read(prompt);DateTime date;
                if(DateTime.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date))return value;
                Console.WriteLine("Введите дату в формате ГГГГ-ММ-ДД, например 2026-12-01.");}
        }
        private static void Menu(string json)
        {
            var rows=new JavaScriptSerializer().DeserializeObject(json) as object[];
            if(rows==null){Show(json);return;}
            foreach(var row in rows){var item=(Dictionary<string,object>)row;Console.WriteLine("  "+item["Id"]+" — "+item["Name"]);}
        }
        private static bool HasAction(string json,int id)
        {
            var rows=(object[])new JavaScriptSerializer().DeserializeObject(json);
            foreach(var row in rows)if(Convert.ToInt32(((Dictionary<string,object>)row)["Id"])==id)return true;
            return false;
        }
        private static Dictionary<string,string> Inputs(int action)
        {
            var a=new Dictionary<string,string>();
            if(action==101||action==121||action==220)a["id"]=Id("ID объекта жилья").ToString();
            if(action==201||action==210||action==230||action==231||action==240||action==310||action==311||action==312)a["id"]=Id("ID сделки").ToString();
            if(action==321)a["id"]=Id("ID документа из списка СЭД").ToString();
            if(action==110){a["address"]=Read("Адрес");a["price"]=Money("Месячная цена",false);a["document"]=Read("Имя файла документа (демо, например ownership.pdf)");a["photo"]=Read("Имя файла фото (Enter — без фото)");}
            if(action==220){a["agent"]=Id("ID агента (31 — Анна)").ToString();a["rent"]=Money("Предлагаемая месячная арендная плата",false);}
            if(action==240)a["reason"]=Read("Причина расторжения");
            if(action==310){a["start"]=Date("Начало аренды: ГГГГ-ММ-ДД");a["end"]=Date("Конец аренды: ГГГГ-ММ-ДД");a["deposit"]=Money("Залог",false);}
            if(action==231){a["bank"]=Choice("ID банка: 1 — Сбер, 2 — ВТБ",1,2).ToString();a["success"]=Choice("Ответ банка (ДЕМО): 1 — успех, 0 — отказ",0,1).ToString();}
            if(action==312){a["refund"]=Money("Согласованный возврат залога (0 — без возврата)",false);
                if(Decimal.Parse(a["refund"],CultureInfo.InvariantCulture)>0)a["success"]=Choice("Ответ банка на возврат (ДЕМО): 1 — успех, 0 — отказ",0,1).ToString();}
            return a;
        }
        public static int Main()
        {
            Console.InputEncoding=Encoding.UTF8;Console.OutputEncoding=Encoding.UTF8;
            Console.Title="ЖилиБыли — жилищное агентство";
            Console.WriteLine("========================================================");
            Console.WriteLine(" ЖИЛИБЫЛИ | Консольная демонстрация четырёх прецедентов");
            Console.WriteLine("========================================================");
            Console.WriteLine("Данные хранятся в памяти до закрытия программы.");
            Console.WriteLine("СЭД и банки — имитации. Реальные платежи не выполняются.");
            Console.WriteLine("Строки > Класс.Метод появляются непосредственно при вызове.");
            Console.WriteLine("Для примера уже есть доступное жильё ID 1 за 45000.");
            var app=new JiliByli();
            try
            {
                for(;;)
                {
                    Console.WriteLine("\n--- ВЫБОР РОЛИ ---");Menu(app.GetRoles());int role=Id("ID роли (0 — выход)");if(role==0)return 0;
                    int profile;
                    try{Menu(app.GetProfiles(role));profile=Id("ID вашего профиля");Show(app.SelectProfile(role,profile));}
                    catch(InvalidOperationException e){Console.WriteLine(e.Message);continue;}
                    for(;;)
                    {
                        Console.WriteLine("\n--- ДЕЙСТВИЯ | профиль ID "+profile+" ---");string actions=app.GetActions(profile);Menu(actions);
                        int action=Id("ID действия (0 — сменить профиль, -1 — выход)");
                        if(action==-1)return 0;if(action==0)break;
                        if(!HasAction(actions,action)){Show(app.Execute(profile,action,"{}"));continue;}
                        var data=Inputs(action);
                        Console.WriteLine("\n--- ВЫПОЛНЕНИЕ ---");Show(app.Execute(profile,action,new JavaScriptSerializer().Serialize(data)));
                    }
                }
            }
            catch(OperationCanceledException){return 0;}
        }
    }
}
