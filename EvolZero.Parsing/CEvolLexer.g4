lexer grammar CEvolLexer;

// Ключевые слова
NAMESPACE: 'namespace';
USING: 'using';
CLASS    : 'class';
LIFETIMES    : 'lifetimes';
UNSAFE       : 'unsafe';
IF       : 'if';
ELSEIF     : 'else if';
ELSE     : 'else';
WHILE    : 'while';
RETURN   : 'return';
THIS   : 'this';
LOC  : 'loc';
NEW : 'new';
VAL : 'val';
CONSTRUCTOR : 'ctor';
DESTRUCTOR : 'dtor';
REFO : 'refo';
REF : 'ref';
OWN : 'own';
CONST : 'const';
TRUE : 'true';
FALSE : 'false';

// Операторы и знаки
ASSIGN   : '=';
PLUS     : '+';
MINUS    : '-';
MUL      : '*';
DIV      : '/';
BIT_AND  : '&';
BIT_OR   : '|';
AND  : '&&';
OR   : '||';
BIT_XOR  : '^';
EQ       : '==';
NEQ      : '!=';
LT       : '<';
GT       : '>';
EXCHANGE : '<-';
LPAREN   : '(';
RPAREN   : ')';
LBRACE   : '{';
RBRACE   : '}';
LBRACK : '[' ;
RBRACK : ']' ;
SEMICOLON: ';';
COMMA : ',';
DOT : '.' ;
LIFETIMEASSING : '>=';

// Модификаторы
PUBLIC : 'public';
PRIVATE : 'private';
STATIC : 'static';
READONLY : 'readonly';
EXTERN : 'extern';
INFARGS : 'infargs';

// Идентификаторы и литералы
IDENTIFIER : [a-zA-Z_][a-zA-Z0-9_]*;
NUMBER     : [0-9]+('.'[0-9]+)?;
WS         : [ \t\r\n]+ -> skip;
STRING     : '"' ( '\\' . | ~["\\\r\n] )* '"';

LINE_COMMENT
    : '//' ~[\r\n]* -> channel(HIDDEN)
    ;