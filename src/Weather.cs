using System;
using System.Net;
using System.Threading;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Globalization;
namespace NexusPanel {
 static class Weather {
 public static volatile string Temperature="-- °C", Condition="Consultando clima", Status="Aguardando conexão";
 static DateTime next=DateTime.MinValue; static int busy;
 public static void Refresh(){ if(DateTime.UtcNow<next || Interlocked.Exchange(ref busy,1)!=0)return; next=DateTime.UtcNow.AddMinutes(15); ThreadPool.QueueUserWorkItem(delegate {
 try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
 var req=(HttpWebRequest)WebRequest.Create("https://api.open-meteo.com/v1/forecast?latitude=-7.115&longitude=-34.864&current=temperature_2m,weather_code&timezone=America%2FFortaleza"); req.Timeout=10000; req.ReadWriteTimeout=10000;
 using(var response=req.GetResponse()) using(var reader=new System.IO.StreamReader(response.GetResponseStream())) {
 var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(reader.ReadToEnd()); var current=(Dictionary<string,object>)root["current"];
 Temperature=Convert.ToDouble(current["temperature_2m"],CultureInfo.InvariantCulture).ToString("0",CultureInfo.InvariantCulture)+" °C";
 int code=Convert.ToInt32(current["weather_code"]); Condition=code==0?"Céu limpo":code<=2?"Parcialmente nublado":code==3?"Nublado":code<=48?"Neblina":code<=57?"Garoa":code<=67?"Chuva":code<=77?"Precipitação":code<=82?"Pancadas de chuva":"Trovoadas";
 Status="Atualizado às "+DateTime.UtcNow.AddHours(-3).ToString("HH:mm"); }
 } catch(Exception ex){Status="Clima sem conexão"; if(Temperature=="-- °C")Condition="Indisponível"; Paths.WriteLog("Clima: "+ex.Message);} finally{Interlocked.Exchange(ref busy,0);} }); }
 }
}