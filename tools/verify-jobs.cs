using System;
using PartPilot;
class VerifyJobs {
 static void Main(string[] args){
  var a=Job.Load(args[0]);var b=Job.Load(args[1]);var c=Job.Load(args[2]);
  if(a.Kind!="plate"||!a.Matches(60000-360*Math.PI)||b.Kind!="sleeve"||!b.Matches(5000*Math.PI)||c.D!=8||!c.Matches(60000-640*Math.PI))throw new Exception("样件不符");
  var bracket=Job.Load(args[3]);if(bracket.Kind!="free"||bracket.Steps.Length<2||!bracket.Matches(18000-90*Math.PI))throw new Exception("L形角座体积或步骤不符");
  for(int i=4;i<args.Length;i++){bool refused=false;try{Job.Load(args[i]);}catch(System.IO.InvalidDataException){refused=true;}if(!refused)throw new Exception("错误任务被接受");}
  Console.WriteLine("Windows 导入器通过 4 个真实任务包和 "+(args.Length-4)+" 个无效任务包的验证。");
 }
}
