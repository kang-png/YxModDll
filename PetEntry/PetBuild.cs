using System;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
class PetBuild {
 static void Main(){
 using(var m=ModuleDefinition.ReadModule("Assembly-CSharp-firstpass.dll"))
 using(var p=ModuleDefinition.ReadModule("CandyPet.dll")){
  var run=m.GetType("Steamworks.SteamAPI").Methods.Single(x=>x.Name=="RunCallbacks");
  var attach=p.GetType("CandyPark.PetButton").Methods.Single(x=>x.Name=="Attach");
  var il=run.Body.GetILProcessor();
  il.InsertBefore(run.Body.Instructions.Last(),il.Create(OpCodes.Call,m.ImportReference(attach)));
  m.Write("PetFirst.dll");
  var core=p.AssemblyReferences.Single(x=>x.Name=="mscorlib" && x.Version.Major==4);
  foreach(var r in p.GetTypeReferences().Where(x=>x.Scope.Name=="mscorlib"))r.Scope=core;
  foreach(var r in p.AssemblyReferences.Where(x=>x.Name=="mscorlib" && x!=core).ToArray())p.AssemblyReferences.Remove(r);
  p.Write("PetButtonReady.dll");
 }
 }
}