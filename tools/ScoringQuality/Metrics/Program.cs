using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.Json;
foreach(var path in args){
var root=CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot();
var body=root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.Text=="Score").Body!;
var operands=new List<string>();var operators=new List<string>();
foreach(var t in body.DescendantTokens()){
if(t.IsKind(SyntaxKind.IdentifierToken)||t.IsKind(SyntaxKind.NumericLiteralToken)||t.IsKind(SyntaxKind.StringLiteralToken))operands.Add(t.Text);
else operators.Add(t.Text);
}
int n1=operators.Distinct().Count(),n2=operands.Distinct().Count(),N1=operators.Count,N2=operands.Count;
double V=(N1+N2)*Math.Log2(n1+n2),D=n1/2.0*N2/n2;
int cc=1+body.DescendantNodes().Count(n=>n is IfStatementSyntax or ConditionalExpressionSyntax || n.IsKind(SyntaxKind.LogicalAndExpression)||n.IsKind(SyntaxKind.LogicalOrExpression)||n.IsKind(SyntaxKind.CoalesceExpression));
Console.WriteLine(JsonSerializer.Serialize(new{path,UniqueOperators=n1,UniqueOperands=n2,TotalOperators=N1,TotalOperands=N2,Vocabulary=n1+n2,Length=N1+N2,V,D,E=D*V,B=V/3000,CC=cc,Operators=operators.GroupBy(x=>x).ToDictionary(g=>g.Key,g=>g.Count()),Operands=operands.GroupBy(x=>x).ToDictionary(g=>g.Key,g=>g.Count())}));
}
