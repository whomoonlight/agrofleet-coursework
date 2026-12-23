# Курсовой проект AgroFleet

Точка входа проекта — [main.tex](main.tex). Основной текст и иллюстрации находятся в [report.tex](report.tex). Бланк для руководителя хранится в [review.tex](review.tex). Собранный проект доступен в [PDF](AgroFleet.pdf).

## Сборка

Выполните из каталога `coursework` с установленными XeLaTeX и latexmk.

~~~bash
latexmk -xelatex -interaction=nonstopmode -halt-on-error -jobname=AgroFleet main.tex
~~~

В Overleaf выберите компилятор XeLaTeX и главный файл `main.tex`. Каталоги `fonts` и `figures` загружаются вместе с исходниками.

Использована версия XeLaTeX-шаблона В. А. Калитвина из [коммита 5ea3a65](https://github.com/kalitvin/tim_coursework_template/tree/5ea3a650323600a8dc0ee3f7d1def377bc36e050/XeLaTeX). В оригинальном классе команда `\cwstudent` запоминает ФИО, но титул не выводит его. В локальной копии титул выводит переданное ФИО, а отступы скорректированы, чтобы титул помещался на одной странице. Данные руководителя предусмотрены бланком для заполнения.

Поля 25, 10, 20 и 20 мм заданы в `main.tex` для левой, правой, верхней и нижней сторон соответственно. Абзацный отступ составляет 1,25 см. Со страницы 2 номер располагается сверху по центру листа. [Положение РГАУ-МСХА, пункты 8.2–8.4](https://www.timacad.ru/sveden/files/2_pologhenie_o_kursovoy_rabote-proekte.pdf#page=9)
