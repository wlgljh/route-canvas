using System;
using System.Windows;
using System.Windows.Controls;

namespace RouteCanvas
{
    internal sealed partial class Desktop
    {
        internal void Exercise()
        {
            Action<bool,string> check=(ok,what)=> {if(!ok)throw new Exception("Desktop: "+what);};
            check(target.Text=="/stock?sku=B-204&site=SHA","initial request");
            target.Text="/stock?site=SZX&sku=B-204";
            Run();
            check(work.ValueFor("depot")=="SZX" && work.Response.Json.Contains("42"),"request update");
            target.Text="/bad?site=SHA";
            Run();
            check(work.Response.Status==400 && status.Text.Length>0,"invalid request status");
            RunWithValuesForTest();
            graph.Connect(1,true,-1);
            check(target.Text=="/stock?sku=B-204","port click refresh");
            Run();
            check(work.Response.Status==409,"ambiguous request");
            Change("list",()=>work.Edit(r=>r.Many=true));
            Run();
            check(work.Response.Status==200 && work.Response.Records.Count==2,"list response");
            expanded=true;Refresh();
            check(details.Visibility==Visibility.Collapsed && console.Visibility==Visibility.Collapsed,"expanded");
            Run();
            check(!expanded && details.Visibility==Visibility.Visible && console.Visibility==Visibility.Visible,"restore results");
            Undo();
            check(!R.Many,"undo list");
            Redo();
            check(R.Many,"redo list");
            work.Use(Store.Sample());
            ResetMain();
            check(work.Runs.Count==1 && !work.Dirty && target.Text.Contains("SHA"),"sample restore");
            Console.WriteLine("Desktop controller: 10 workflow checks passed");
        }
        private void RunWithValuesForTest()
        {
            target.Text="/stock?site=SHA&sku=B-204";
            Run();
        }
    }
}
