using ReadEnvoy;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReadStatistics
{
    public partial class Form1 : Form
    {
        Envoy re;
        System.Threading.Timer t;

        public Form1()
        {
            InitializeComponent();
            re = new Envoy("10.0.0.216",
                            "eyJraWQiOiI3ZDEwMDA1ZC03ODk5LTRkMGQtYmNiNC0yNDRmOThlZTE1NmIiLCJ0eXAiOiJKV1QiLCJhbGciOiJFUzI1NiJ9.eyJhdWQiOiIxMjE4MjgwNTY3MDQiLCJpc3MiOiJFbnRyZXoiLCJlbnBoYXNlVXNlciI6Im93bmVyIiwiZXhwIjoxNzk4NTMwMjkyLCJpYXQiOjE3NjY5OTQyOTIsImp0aSI6ImVhMjQ2MTA1LWVlZDMtNGYyYy05NTlkLTI3MTdkNjRlY2E2NiIsInVzZXJuYW1lIjoiZnJhbmtAZnJhbmtzd29ya3Nob3AuY29tLmF1In0.9PkEZBzgNVgS0wl_vVAd1rP20BM9LIsjWo7PLlpZSCw4EGmpmakdw-SK31Vdg7nqbI5QssxDQ0qs_zHsBMR2AQ",
                            @"Persist Security Info=False;Integrated Security=SSPI; database = Electricity; server = Server");
            //re.ReadInverters();

            //t = new System.Threading.Timer(T_Tick, null, 1000, Timeout.Infinite);
        }

        private void T_Tick(object state)
        {

            int next_time = re.ReadPower();
            if (next_time < 0)
                next_time = 1;
            t.Change(next_time * 1000, Timeout.Infinite);
        }

        private void button1_Click(object sender, EventArgs e)
        {
            re.ReadPower();
        }

        private void button2_Click(object sender, EventArgs e)
        {
            re.ReadInverters();
        }

        private void button3_Click(object sender, EventArgs e)
        {
            re.ReadHistory();
        }
    }
}
