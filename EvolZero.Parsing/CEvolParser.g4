parser grammar CEvolParser;

options { tokenVocab = CEvolLexer; }

// --- Точка входа ---
program : namespaceDecl usingDecl* (classDecl | functionDecl | fieldDecl | abstractFunctionDecl)* EOF;

namespaceDecl : NAMESPACE IDENTIFIER SEMICOLON ;
usingDecl : USING IDENTIFIER SEMICOLON ;

// --- Модификаторы ---
// Модификаторы доступа: public, private (опционально)
accessModifier : PUBLIC | PRIVATE ;

// Дополнительные модификаторы: static, readonly (в любом количестве и порядке)
extraModifier : STATIC | READONLY | EXTERN | INFARGS | CONST;
qualifier : REFO | REF | arraySpec | OWN;

// --- Типы данных ---
arraySpec : LBRACK expression? RBRACK ;
typeSpec : (qualifier)* IDENTIFIER genericSpec? arraySpec* ;
genericSpec : LT typeSpec (COMMA typeSpec)* GT ;


// --- Объявления ---
classDecl : CLASS IDENTIFIER genericSpec? LBRACE (fieldDecl | functionDecl | abstractFunctionDecl | constructorDecl | desctructorDecl)* RBRACE ;
fieldDecl : accessModifier? extraModifier* typeSpec IDENTIFIER (ASSIGN expression)? SEMICOLON ;

functionDecl : accessModifier? extraModifier* typeSpec IDENTIFIER LPAREN params? RPAREN lifetimesDecl? block ;
abstractFunctionDecl : accessModifier? extraModifier* typeSpec IDENTIFIER LPAREN params? RPAREN SEMICOLON ;
constructorDecl : accessModifier? extraModifier* CONSTRUCTOR LPAREN params? RPAREN lifetimesDecl? block ;
desctructorDecl : accessModifier? extraModifier* DESTRUCTOR LPAREN RPAREN block ;

args : expression (COMMA expression)* ;
params : typeSpec IDENTIFIER (COMMA typeSpec IDENTIFIER)* ;

lifetimeMember : (RETURN | THIS | IDENTIFIER) ;
lifetimeDecl : lifetimeMember LIFETIMEASSING lifetimeMember ;
lifetimesArgs : lifetimeDecl (COMMA lifetimeDecl)* ;
lifetimesDecl : LIFETIMES LPAREN lifetimesArgs? RPAREN ;


// --- Инструкции ---
block : LBRACE statement* RBRACE ;
unsafeStatement : UNSAFE block ;
ifStatement : IF LPAREN expression RPAREN block elseIfStatement* elseStatement? ;
elseIfStatement : ELSEIF LPAREN expression RPAREN block ;
elseStatement : ELSE block ;
whileStatement : WHILE LPAREN expression RPAREN block ;

objectInitializerParams : expression (COMMA expression)* COMMA? ;
objectInitializer : LBRACE objectInitializerParams? RBRACE ;

statement 
    : fieldDecl                      # VarDeclStmt
    | ifStatement                    # IfStmt
    | whileStatement                 # WhileStmt
    | RETURN expression SEMICOLON    # ReturnStmt
    | block                          # BlockStmt
    | unsafeStatement                # UnsafeStmt
    | expression SEMICOLON           # ExprStmt
    ;

// --- Выражения ---
expression 
    : MINUS? NUMBER                                                           # NumberExpr
    | TRUE                                                                    # TrueExpr
    | FALSE                                                                   # FalseExpr
    | STRING                                                                  # StringExpr
    | IDENTIFIER                                                              # IdExpr
    | LPAREN expression RPAREN                                                # ParenExpr

    | VAL typeSpec ( LPAREN args? RPAREN )? objectInitializer?                # ValExpr
    | NEW typeSpec ( LPAREN args? RPAREN )? objectInitializer?                # NewExpr

    | IDENTIFIER LPAREN args? RPAREN                                          # CallExpr
    | expression LBRACK args RBRACK                                           # IndexExpr
    | expression DOT IDENTIFIER ( LPAREN args? RPAREN )?                      # MemberAccess

    | LPAREN typeSpec RPAREN expression                                       # CastExpr

    | LOC expression                                                          # LocExpr
    | qualifier expression                                                    # QualifierExpr

    | expression (MUL | DIV) expression                                       # MulDivExpr
    | expression (PLUS | MINUS) expression                                    # AddSubExpr
    | expression (LT | GT) expression                                         # LtGtExpr
    | expression (EQ | NEQ) expression                                        # EqNeqExpr
    | expression BIT_AND expression                                           # BitAndExpr
    | expression BIT_XOR expression                                           # BitXorExpr
    | expression BIT_OR expression                                            # BitOrExpr
    | expression AND expression                                               # LogicalAndExpr
    | expression OR expression                                                # LogicalOrExpr
    | expression EXCHANGE expression                                          # ExchangeExpr

    | expression ASSIGN expression                                            # AssignExpr
    ;