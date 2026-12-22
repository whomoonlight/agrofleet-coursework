# Курсовой проект AgroFleet

Точка входа — [main.tex](main.tex). Основной текст, таблицы и ссылки на иллюстрации находятся в [report.tex](report.tex). Собранная работа — [AgroFleet.pdf](AgroFleet.pdf).

## Сборка

Выполните из каталога `coursework` с установленными XeLaTeX и latexmk.

~~~bash
latexmk -xelatex -interaction=nonstopmode -halt-on-error -jobname=AgroFleet main.tex
~~~

В Overleaf выберите компилятор XeLaTeX и главный файл `main.tex`. Каталоги `fonts` и `figures` загружаются вместе с исходниками.

Использована версия XeLaTeX-шаблона В. А. Калитвина из [коммита 5ea3a65](https://github.com/kalitvin/tim_coursework_template/tree/5ea3a650323600a8dc0ee3f7d1def377bc36e050/XeLaTeX). В оригинальном классе команда `\cwstudent` запоминает ФИО, но титул не выводит его. В локальной копии титул выводит переданное ФИО, а отступы скорректированы, чтобы титул помещался на одной странице. Данные руководителя предусмотрены бланком для заполнения.
