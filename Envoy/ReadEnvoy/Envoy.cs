using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Policy;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using static System.Net.WebRequestMethods;

/*
 * Use the api_token and api_refresh_token properly
 * Use code to get cloud tokens when they expire.  When it expires, need to update web page to be able to get a new code.
 * 
 */
namespace ReadEnvoy
{
    public class Envoy
    {
        const int PERIOD = 15 * 60; // 15 minutes
        const int MAX_OVERSHOOT = 25; // seconds; keep the time if we are withing 20 seconds, otherwise it probably means we missed the interval

        const string SecurityCodeName = "CLOUD_API_CODE";
        const string SecurityCloudName = "CLOUD_API_SECURITY";


        EnvoyDB db;
        string hostname;
        string token;
        string api_token = "eyJhbGciOiJSUzI1NiJ9.eyJhcHBfdHlwZSI6InN5c3RlbSIsInVzZXJfbmFtZSI6ImZyYW5rQGZyYW5rc3dvcmtzaG9wLmNvbS5hdSIsImVubF9jaWQiOiIiLCJlbmxfcGFzc3dvcmRfbGFzdF9jaGFuZ2VkIjoiMTczMjc3NTY1MCIsImF1dGhvcml0aWVzIjpbIlJPTEVfVVNFUiJdLCJjbGllbnRfaWQiOiJlMzhjNjRlMDc3ZDRiZTdmMmExOTc0MGY0N2E2YmE3MCIsImF1ZCI6WyJvYXV0aDItcmVzb3VyY2UiXSwiaXNfaW50ZXJuYWxfYXBwIjpmYWxzZSwic2NvcGUiOlsicmVhZCIsIndyaXRlIl0sImV4cCI6MTc2Nzg2MzMzNCwiZW5sX3VpZCI6IjE2NzEwMTciLCJhcHBfSWQiOiIxNDA5NjI1MTg2OTA0IiwianRpIjoiOGUzNTk3NjItNDFmYi00MGE5LWFiYzAtMWM3ZWE4M2ViNjU4In0.RbuZcsQgH57didKlw9yEIMrZvaLHERtniMY-zK7VWgyy8aBBF-9RLn8SSVdj9FA66LgVZEn7IXIIIXHRJVheFSUI5X3pC8pUnT4huKcd4d_fJ4DTB9kEtWgZRqTlZB-Ox_B3RwazRhKnQ9m67NHSmuE3V1dRZNJnnO1OHaIy0kM";
        string api_refresh_token = "eyJhbGciOiJSUzI1NiJ9.eyJhcHBfdHlwZSI6InN5c3RlbSIsInVzZXJfbmFtZSI6ImZyYW5rQGZyYW5rc3dvcmtzaG9wLmNvbS5hdSIsImVubF9jaWQiOiIiLCJlbmxfcGFzc3dvcmRfbGFzdF9jaGFuZ2VkIjoiMTczMjc3NTY1MCIsImF1dGhvcml0aWVzIjpbIlJPTEVfVVNFUiJdLCJjbGllbnRfaWQiOiJlMzhjNjRlMDc3ZDRiZTdmMmExOTc0MGY0N2E2YmE3MCIsImF1ZCI6WyJvYXV0aDItcmVzb3VyY2UiXSwiaXNfaW50ZXJuYWxfYXBwIjpmYWxzZSwic2NvcGUiOlsicmVhZCIsIndyaXRlIl0sImF0aSI6IjhlMzU5NzYyLTQxZmItNDBhOS1hYmMwLTFjN2VhODNlYjY1OCIsImV4cCI6MTc3MDQwNjY4MCwiZW5sX3VpZCI6IjE2NzEwMTciLCJhcHBfSWQiOiIxNDA5NjI1MTg2OTA0IiwianRpIjoiYmVjZWQ2NjYtYzMwYy00ZmY3LWEzNjAtNDdmMmE5ZWUxOGUxIn0.NxP2aS5LIfYznVYRlyawZMWsntY9CrRugYLYBn_BdMU8qcKtSrREyvN2uJUvCLYXsUbI7in-x6WIaQkLS701WRVtSGu1REwu16LFSF8L7XvYYnca2mVOnVrw4Ya3Zpu6oofy6wF_PVjzhrM-a695wHuGwIfmFxhaMx325Zp2hoo";
        string token_type ="bearer";
        long api_token_expiry;

        dynamic cloud_security = null;

        public Envoy(string hostname, string token, string connectString)
        {
            this.hostname = hostname;
            this.token = token;
            db = new EnvoyDB(connectString);
        }

        public int ReadPower()
        {
            while (true)
            {
                Trace.TraceInformation($"Poll");

                int production_readingtime = 0;
                int production_whToday = 0;
                int consumption_readingtime = 0;
                int consumption_whToday = 0;

                long pollUnixSeconds = new DateTimeOffset(DateTime.Now).ToUnixTimeSeconds();
                string json = QueryJSONLocal("https://" + hostname + "/production.json?details=0", token);
                if (json == null)
                {
                    return 1;
                }
                Trace.TraceInformation("Response: " + json);
                long nowUnixSeconds = new DateTimeOffset(DateTime.Now).ToUnixTimeSeconds();
                dynamic data = JsonConvert.DeserializeObject(json);
                foreach (var d in data.production)
                {
                    if (d.type == "eim" && d.measurementType == "production")
                    {
                        production_readingtime = d.readingTime;
                        production_whToday = d.whToday;
                    }
                }
                foreach (var d in data.consumption)
                {
                    if (d.type == "eim" && d.measurementType == "total-consumption")
                    {
                        consumption_readingtime = d.readingTime;
                        consumption_whToday = d.whToday;
                    }
                }
                DateTime dt = DateTimeOffset.FromUnixTimeSeconds(production_readingtime).LocalDateTime;
                Trace.TraceInformation($"Reading:{production_readingtime} Now:{nowUnixSeconds} {dt.ToString()}: Production: {production_whToday} Consumption: {consumption_whToday}");

                // We want to align readings to 5 minute intervals
                // We need to set the timer in the service to happen just after the 5 minute mark
                // Do we use the production reading time or the current time?
                long current_period= (production_readingtime / PERIOD) * PERIOD;
                int overshoot = (int)(production_readingtime - current_period);

                Trace.TraceInformation($"time_t:    {production_readingtime}");
                Trace.TraceInformation($"mod:       {(production_readingtime / PERIOD) * PERIOD}");
                Trace.TraceInformation($"overshoot: {overshoot}");

                int next_time = (production_readingtime / PERIOD + 1) * PERIOD;
                Trace.TraceInformation($"next_time: {next_time}");

                int time_delay = next_time - production_readingtime;
                //time_delay -= (int)(nowUnixSeconds - pollUnixSeconds); // Remove time taken to do the poll


                int sleep = time_delay + 10;

                Trace.TraceInformation($"sleep:     {sleep}");
                Trace.TraceInformation($"eta:       {DateTime.Now.AddSeconds(sleep).ToString()}");

                if (overshoot < MAX_OVERSHOOT)
                {
                    // store time in localtime
                    long current_period_localtime = DateTimeOffset.FromUnixTimeSeconds(current_period).ToLocalTime().ToUnixTimeSeconds();

                    db.AddUsageData(current_period_localtime, consumption_whToday, production_whToday, PERIOD, fromCloud: false);
                }

                //Thread.Sleep( (time_delay+1) * 1000); // add one second to be sure we are past the interval
                return sleep; // conservative next time

            }
        }

        public void ReadInverters()
        {
            string json = QueryJSONLocal("https://" + hostname + "/api/v1/production/inverters", token);
            dynamic data = JsonConvert.DeserializeObject(json);
            var x = data;
            foreach ( var inverter in data)
            {
                string serialNumber = inverter.serialNumber;
                int lastReportDate = inverter.lastReportDate;
                int lastReportWatts = inverter.lastReportWatts;
                int maxReportWatts = inverter.maxReportWatts;

                db.AddInverterReading(serialNumber, lastReportDate, lastReportWatts, maxReportWatts);
            }
        }

        string QueryJSONLocal(string url, string token = null )
        {
            var cookies = new CookieContainer();
            var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true,
                CookieContainer = cookies,
                UseCookies = true
            };
            using (HttpClient client = new HttpClient(handler))
            {
                client.Timeout = TimeSpan.FromSeconds(30);
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

                try
                {
                    var response = client.GetAsync(url).Result;
                    if (response.IsSuccessStatusCode)
                    {
                        var content = response.Content;
                        string json = content.ReadAsStringAsync().Result;
                        //Trace.TraceInformation(json);
                        return json;
                    }
                }
                catch (Exception ex)
                {
                    Trace.TraceInformation("Exception caught waiting for http request: " + ex.ToString());
                }
            }
            return null;
        }


        string QueryJSONRemote(string url, string token = null)
        {
            string ClientID = "e38c64e077d4be7f2a19740f47a6ba70";
            string ClientSecret = "439ae4271662a383e47af922ed6e718c";
            string ApiKey = "e042144bfd5f3d322f44abc19192573d";
            string AuthorisationUrl = $"https://api.enphaseenergy.com/oauth/authorize?response_type=code&client_id={ClientID}";
            //string gateway/systemId/serialno = "121828056704";
            string siteId = "1460367";
            string enphaseUserId = "4d5459334d5441784e773d3d0a";

            // go to here to request the code:  https://api.enphaseenergy.com/oauth/authorize?response_type=code&client_id=e38c64e077d4be7f2a19740f47a6ba70&redirect_uri=https://api.enphaseenergy.com/oauth/redirect_uri

            if (cloud_security == null)
            {
                var cloud_security_json = db.GetSecurityData(SecurityCloudName);
                if (cloud_security_json != null)
                {
                    cloud_security = JsonConvert.DeserializeObject(cloud_security_json);
                }

                if (cloud_security == null)
                {
                    // get new security
                    // look for the code
                    dynamic code_data = null;
                    string code_data_json = db.GetSecurityData(SecurityCodeName);
                    if (code_data_json != null)
                    {
                        code_data = JsonConvert.DeserializeObject(code_data_json);
                    }

                    if (code_data == null)
                    {
                        throw new Exception("No cloud security code found to renew security tokens");
                    }

                    // code is use once
                    db.DelSecurityData(SecurityCodeName);

                    // request new tokens
                    {
                        var cookies = new CookieContainer();
                        var handler = new HttpClientHandler
                        {
                            ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true,
                            CookieContainer = cookies,
                            UseCookies = true
                        };
                        using (HttpClient client = new HttpClient(handler))
                        {
                            string redirect_uri = code_data.redirect_uri;
                            string code = code_data.code;

                            url = $"https://api.enphaseenergy.com/oauth/token?grant_type=authorization_code&redirect_uri={Uri.EscapeDataString(redirect_uri)}&code={code}";

                            string auth_token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientID}:{ClientSecret}"));
                            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", auth_token);
                            client.DefaultRequestHeaders.Add("key", ApiKey);

                            var response = client.PostAsync(url, null).GetAwaiter().GetResult();
                            if (response.IsSuccessStatusCode)
                            {
                                var content = response.Content;
                                cloud_security_json = content.ReadAsStringAsync().Result;
                                cloud_security = JsonConvert.DeserializeObject(cloud_security_json);
                                cloud_security.timestamp = DateTimeOffset.Now.ToUnixTimeSeconds();
                                db.PutSecurityData(SecurityCloudName, cloud_security);
                                api_token = cloud_security.access_token;
                                api_token_expiry = (long)cloud_security.timestamp + (long)cloud_security.expires_in;

                                token_type = cloud_security.token_type;
                                //Trace.TraceInformation(json);
                            }
                            //else
                            //{
                            //    return null;
                            //}
                        }
                    }
                }

                if ( cloud_security != null)
                {
                    long now = DateTimeOffset.Now.ToUnixTimeSeconds();
                    long expiry = cloud_security.timestamp + (long)cloud_security.expires_in - 300; // 5 minutes leeway
                    if (now >= expiry)
                    {
                        // need to refresh token
                        var cookies = new CookieContainer();
                        var handler = new HttpClientHandler
                        {
                            ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true,
                            CookieContainer = cookies,
                            UseCookies = true
                        };
                        using (HttpClient client = new HttpClient(handler))
                        {
                            url = $"https://api.enphaseenergy.com/oauth/token?grant_type=refresh_token&refresh_token={cloud_security.refresh_token}";
                            string auth_token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientID}:{ClientSecret}"));
                            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", auth_token);
                            client.DefaultRequestHeaders.Add("key", ApiKey);
                            var response = client.PostAsync(url, null).GetAwaiter().GetResult();
                            if (response.IsSuccessStatusCode)
                            {
                                var content = response.Content;
                                string json = content.ReadAsStringAsync().Result;
                                dynamic data = JsonConvert.DeserializeObject(json);
                                data.timestamp = DateTimeOffset.Now.ToUnixTimeSeconds();
                                db.PutSecurityData(SecurityCloudName, data);
                                api_token = data.access_token;
                                api_token_expiry = (long)data.timestamp + (long)data.api_token_expiry;
                                token_type = data.token_type;
                                //Trace.TraceInformation(json);
                            }
                            //else
                            //{
                            //    return null;
                            //}
                        }
                    }
                    else
                    {
                        api_token = cloud_security.access_token;
                        token_type = cloud_security.token_type;
                    }
                }

            }

            {
                var cookies = new CookieContainer();
                var handler = new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (message, cert, chain, errors) => true,
                    CookieContainer = cookies,
                    UseCookies = true
                };
                using (HttpClient client = new HttpClient(handler))
                {
                    /*
                        Relevant endpoints
                        - GET /api/v4/systems/{system_id}/summary
                        - GET /api/v4/systems/{system_id}/energy_lifetime
                        - GET /api/v4/systems/{system_id}/consumption_lifetime
                        - GET /api/v4/systems/{system_id}/energy?start_at=...&end_at=...
                        - GET /api/v4/systems/{system_id}/consumption?start_at=...&end_at=...
                     */
                    // url = $@"https://api.enphaseenergy.com/api/v2/systems/{systemId}/stats?key={apiKey}&user_id={userId}&start_at={start}";

                    //string enphaseApiKey = "09bb943c16851d5404dc115157ac7882";
                    //url = $"https://api.enphaseenergy.com/api/v2/systems/{systemId}/summary?key={enphaseApiKey}&user_id={enphaseUserId}";
                    //url = $"https://api.enphaseenergy.com/api/v4/systems";
                    int start_date = 1767225600;
                    //url = $"https://api.enphaseenergy.com/api/v4/systems/{systemId}/rgm_stats?start_at={start_date}";//?start_at={start}&end_at={end}";
                    //url = $"https://api.enphaseenergy.com/api/v4/systems/{systemId}/telemetry/consumption_meter?start_at={start_date}&granularity=day";     // consumption from start of day for "granularity". day, or week.



                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(token_type, api_token);
                    client.DefaultRequestHeaders.Add("key", ApiKey);
                    //client.DefaultRequestHeaders.Add("user_id", enphaseUserId);
                    //client.DefaultRequestHeaders.Add("X-Api-Key", enphaseApiKey);

                    // curl --location -g --request GET 'https://api.enphaseenergy.com/api/v4/systems?key=b2b2fd806ed13efb463691b436957798' --header 'Authorization: Bearer unique_access_token'


                    var response = client.GetAsync(url).Result;
                    if (response.IsSuccessStatusCode)
                    {
                        var content = response.Content;
                        string json = content.ReadAsStringAsync().Result;
                        //Trace.TraceInformation(json);
                        return json;
                    }
                }
            }
            return null;
        }

        public void ReadHistory()
        {
            string hostname = "api.enphaseenergy.com";
            string system_id = "1460367";

            // start date is the utc seconds at the start of the day
            long start_date = new DateTimeOffset(DateTime.Now.Date).ToUnixTimeSeconds();
            start_date = new DateTimeOffset(new DateTime(2026, 1, 10)).ToUnixTimeSeconds();

            System.Diagnostics.Debug.WriteLine($"Start date: {start_date}");
            string url_prod = $"https://api.enphaseenergy.com/api/v4/systems/{system_id}/telemetry/production_meter?start_at={start_date}&granularity=day"; 
            string json_prod = QueryJSONRemote(url_prod, token);

            dynamic data_prod = JsonConvert.DeserializeObject(json_prod);

            string url_cons = $"https://api.enphaseenergy.com/api/v4/systems/{system_id}/telemetry/consumption_meter?start_at={start_date}&granularity=day"; //?start_at={start}&end_at={end}";
            string json_cons = QueryJSONRemote(url_cons, token);

            dynamic data_cons = JsonConvert.DeserializeObject(json_cons);

            System.Diagnostics.Debug.WriteLine($"Production intervals:  {data_prod.intervals.Count} start_at: {data_prod.start_at} end_at: {data_prod.end_at}");
            System.Diagnostics.Debug.WriteLine($"Consumption intervals: {data_cons.intervals.Count} start_at: {data_cons.start_at} end_at: {data_cons.end_at}");

            // read the data
            int consumed_sum = 0;
            int produced_sum = 0;
            for (int i = 0; i < data_prod.intervals.Count; i++)
            {
                long t = data_prod.intervals[i].end_at;
                int consumed = data_cons.intervals[i].enwh;
                int produced = data_prod.intervals[i].wh_del;
                int gaps = 0;
                consumed_sum += consumed;
                produced_sum += produced_sum;

                db.UpdateUsageData(t,consumed,produced,consumed_sum,produced_sum,gaps,true);
            }
        }
    }
}
