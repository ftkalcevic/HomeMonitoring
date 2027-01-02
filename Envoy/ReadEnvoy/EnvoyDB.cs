using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace ReadEnvoy
{
    public class EnvoyDB
    {
        const long SECONDS_PER_DAY = 24 * 60 * 60;

        string connectString;
        Dictionary<string, int> inverterMap;
        Dictionary<int, DateTime> lastUpdateMap;

        public EnvoyDB(string connectString)
        {
            inverterMap = new Dictionary<string, int>();
            lastUpdateMap = new Dictionary<int, DateTime>();

            this.connectString = connectString;
            ReadInverters();
        }



        private void ReadInverters()
        {
            using (var con = new SqlConnection(connectString))
            {
                con.Open();
                using (var cmd = new SqlCommand(@"Select I.inverterId,I.serialNumber,MAX(R.timestamp) timestamp
                                                  from Inverters I
                                                  left join InverterReadings R 
                                                        on I.inverterId = R.inverterId
                                                  group by I.inverterId,I.serialNumber", con))
                {
                    using (var rdr = cmd.ExecuteReader())
                    {
                        while ( rdr.Read() )
                        {
                            int inverterId = rdr.GetInt32(0);
                            string serialNumber = rdr.GetString(1);
                            DateTime timestamp = rdr.IsDBNull(2) ? DateTime.MinValue : rdr.GetDateTime(2);
                            inverterMap[serialNumber] = inverterId;
                            lastUpdateMap[inverterId] = timestamp;
                        }
                        rdr.Close();
                    }
                }
                con.Close();
            }
        }

        private int NewInverter(string serialNumber)
        {
            int id=0;
            using (var con = new SqlConnection(connectString))
            {
                con.Open();
                using (var cmd = new SqlCommand(@"INSERT INTO Inverters 
                                                        (serialNumber) 
                                                   OUTPUT Inserted.inverterId
                                                   VALUES (@serialNumber) ", con))
                {
                    cmd.Parameters.Add("@serialNumber",SqlDbType.VarChar).Value = serialNumber;
                    id = (int)cmd.ExecuteScalar();
                    inverterMap[serialNumber] = id;
                    lastUpdateMap[id] = DateTime.MinValue;
                }
                con.Close();
            }
            return id;
        }

        public string GetSecurityData(string name)
        {
            string data = null;
            using (var con = new SqlConnection(connectString))
            {
                con.Open();
                using (var cmd = new SqlCommand(@"Select data from EnphaseSecurity where name = @name", con))
                {
                    cmd.Parameters.Add("@name", SqlDbType.VarChar).Value = name;
                    using (var rdr = cmd.ExecuteReader())
                    {
                        if (rdr.Read())
                        {
                            data = rdr.GetString(0);
                        }
                        rdr.Close();
                    }
                }
                con.Close();
            }
            return data;
        }
        public void AddUsageData(long time, int consumed, int produced, int period, bool fromCloud)
        {
            try
            {
                using (var con = new SqlConnection(connectString))
                {
                    con.Open();

                    // Get the last reading for today.
                    bool hasTodaysReading = false;
                    long last_time = 0;
                    double last_consumed = 0;
                    double last_produced = 0;
                    double last_consumed_daily_sum = 0;
                    double last_produced_daily_sum = 0;
                    bool last_fromCloud = false;
                    using (var cmd = new SqlCommand(@"Select top 1 time, consumed, produced, produced_daily_sum, consumed_daily_sum, fromCloud from EnphaseData order by time desc", con))
                    {
                        using (var rdr = cmd.ExecuteReader())
                        {
                            if (rdr.Read())
                            {
                                last_time = rdr.GetInt64(0);
                                last_consumed = rdr.GetDouble(1);
                                last_produced = rdr.GetDouble(2);
                                last_produced_daily_sum = rdr.GetDouble(3);
                                last_consumed_daily_sum = rdr.GetDouble(4);
                                last_fromCloud = rdr.GetBoolean(5);
                                hasTodaysReading = true;    // maybe
                            }
                            rdr.Close();
                        }
                    }

                    // Is the reading today?
                    long start_of_day = (time / SECONDS_PER_DAY) * SECONDS_PER_DAY;
                    if (hasTodaysReading)
                    {
                        if ((last_time / SECONDS_PER_DAY) * SECONDS_PER_DAY != start_of_day)
                        {
                            hasTodaysReading = false;
                        }
                    }

                    // Do we need to fill gaps?
                    bool gapFill = false;
                    long gapStart = 0; 
                    if (!hasTodaysReading)
                    {
                        gapFill = true;
                        gapStart = start_of_day;
                    }
                    else if (time - last_time > period)
                    {
                        gapFill = true;
                        gapStart = last_time + period;
                    }


                    var table = new DataTable();
                    table.Columns.Add("time", typeof(long));
                    table.Columns.Add("consumed", typeof(double));
                    table.Columns.Add("produced", typeof(double));
                    table.Columns.Add("consumed_daily_sum", typeof(double));
                    table.Columns.Add("produced_daily_sum", typeof(double));
                    table.Columns.Add("gaps", typeof(int));
                    table.Columns.Add("fromCloud", typeof(bool));


                    if (gapFill)
                    {
                        double consumed_diff = consumed - last_consumed_daily_sum;
                        double produced_diff = produced - last_produced_daily_sum;
                        if ( consumed_diff < 0 || produced_diff < 0)
                        {
                            // day roll
                            consumed_diff = consumed;
                            produced_diff = produced;
                            last_consumed_daily_sum = 0;
                            last_produced_daily_sum = 0;
                        }
                        int numGaps = (int)((time - gapStart) / period) + 1;
                        System.Diagnostics.Debug.WriteLine($"numGaps: {numGaps}");
                        for (long t = gapStart, i = 0; t <= time; t += period, i++)
                        {
                            var row = table.NewRow();
                            row["time"] = t;
                            row["consumed"] = consumed_diff / numGaps;
                            row["produced"] = produced_diff / numGaps;
                            row["consumed_daily_sum"] = last_consumed_daily_sum + consumed_diff * (i+1) / numGaps;
                            row["produced_daily_sum"] = last_produced_daily_sum + produced_diff * (i+1) / numGaps;
                            row["gaps"] = numGaps;
                            row["fromCloud"] = fromCloud;
                            table.Rows.Add(row);
                        }
                    }
                    else
                    {
                        System.Diagnostics.Debug.WriteLine($"No gaps");
                        double period_consumed = consumed - last_consumed_daily_sum;
                        double period_produced = produced - last_produced_daily_sum;
                        if (period_consumed < 0 || period_produced < 0)
                        {
                            // day roll
                            period_consumed = consumed;
                            period_produced = produced;
                        }
                        var row = table.NewRow();
                        row["time"] = time;
                        row["consumed"] = period_consumed;
                        row["produced"] = period_produced;
                        row["consumed_daily_sum"] = consumed;
                        row["produced_daily_sum"] = produced;
                        row["gaps"] = 0;
                        row["fromCloud"] = fromCloud;
                        table.Rows.Add(row);
                    }


                    using (var bulk = new SqlBulkCopy(con))
                    {
                        bulk.DestinationTableName = "EnphaseData";

                        bulk.ColumnMappings.Add("time", "time");
                        bulk.ColumnMappings.Add("consumed", "consumed");
                        bulk.ColumnMappings.Add("produced", "produced");
                        bulk.ColumnMappings.Add("consumed_daily_sum", "consumed_daily_sum");
                        bulk.ColumnMappings.Add("produced_daily_sum", "produced_daily_sum");
                        bulk.ColumnMappings.Add("gaps", "gaps");
                        bulk.ColumnMappings.Add("fromCloud", "fromCloud");

                        bulk.WriteToServer(table);
                    }

                    con.Close();
                }
            }
            catch (Exception ex)
            {
                // Just log and ignore the error.  We'll get again next time.
                Trace.TraceError(ex.ToString());
            }
        }

        public void AddInverterReading(string serialNumber, int lastReportDate, int lastReportWatts,int maxReportWatts )
        {
            if ( !inverterMap.ContainsKey(serialNumber) )
            {
                // new inverter
                NewInverter(serialNumber);
            }
            int id = inverterMap[serialNumber];
            DateTime reportDate = DateTimeOffset.FromUnixTimeSeconds(lastReportDate).LocalDateTime;
            int percentage = 100 * lastReportWatts / maxReportWatts;

            if (lastUpdateMap[id] != reportDate)
            {
                using (var con = new SqlConnection(connectString))
                {
                    con.Open();
                    using (var cmd = new SqlCommand(@"
MERGE INTO InverterReadings AS target
USING (VALUES (@inverterId, @timestamp, @watts, @percentage)) AS source (inverterId, timestamp, watts, percentage)
    ON target.inverterId = source.inverterId
WHEN MATCHED THEN
    UPDATE SET 
        timestamp = source.timestamp,
        watts = source.watts,
        percentage = source.percentage
WHEN NOT MATCHED THEN
    INSERT (inverterId, timestamp, watts, percentage)
    VALUES (source.inverterId, source.timestamp, source.watts, source.percentage);", con))
                    {
                        cmd.Parameters.Add("@inverterId", SqlDbType.Int).Value = id;
                        cmd.Parameters.Add("@timestamp", SqlDbType.DateTime).Value = reportDate;
                        cmd.Parameters.Add("@watts", SqlDbType.Int).Value = lastReportWatts;
                        cmd.Parameters.Add("@percentage", SqlDbType.Int).Value = percentage;
                        cmd.ExecuteNonQuery();
                        lastUpdateMap[id] = reportDate;
                    }
                    con.Close();
                }
            }
        }

        internal void PutSecurityData(string securityCloudName, dynamic data)
        {
            try
            {
                using (var con = new SqlConnection(connectString))
                {
                    con.Open();
                    using (var cmd = new SqlCommand(@"
    MERGE INTO EnphaseSecurity AS target
    USING (VALUES (@Name, @Data)) AS source (name, data)
        ON target.name = source.name
    WHEN MATCHED THEN
        UPDATE SET data = source.data
    WHEN NOT MATCHED THEN
        INSERT (name, data)
        VALUES (source.name, source.data);", con))
                    {
                        cmd.Parameters.Add("@Name", SqlDbType.VarChar).SqlValue = securityCloudName;
                        cmd.Parameters.Add("@Data", SqlDbType.VarChar).SqlValue = data.ToString();

                        cmd.ExecuteNonQuery();
                    }
                    con.Close();
                }
            }
            catch (Exception ex)
            {
                // Just log and ignore the error.
                Trace.TraceError(ex.ToString());
            }
        }

        internal void DelSecurityData(string securityCodeName)
        {
            try
            {
                using (var con = new SqlConnection(connectString))
                {
                    con.Open();
                    using (var cmd = new SqlCommand(@"delete from EnphaseSecurity where name = @Name", con))
                    {
                        cmd.Parameters.Add("@Name", SqlDbType.VarChar).SqlValue = securityCodeName;
                        cmd.ExecuteNonQuery();
                    }
                    con.Close();
                }
            }
            catch (Exception ex)
            {
                // Just log and ignore the error.
                Trace.TraceError(ex.ToString());
            }
        }

        internal void UpdateUsageData(long t, int consumed, int produced, int consumed_sum, int produced_sum, int gaps, bool fromCloud)
        {
            try
            {
                using (var con = new SqlConnection(connectString))
                {
                    con.Open();
                    using (var cmd = new SqlCommand(@"
    MERGE INTO EnphaseData AS target
    USING (VALUES ( @time,@consumed,@produced,@consumed_daily_sum,@produced_daily_sum,@gaps,@fromCloud)) AS source 
                  ( time,consumed,produced,consumed_daily_sum,produced_daily_sum,gaps,fromCloud)
        ON target.time = source.time
    WHEN MATCHED THEN
        UPDATE SET consumed=source.consumed,
                   produced=source.produced,
                   consumed_daily_sum=source.consumed_daily_sum,
                   produced_daily_sum=source.produced_daily_sum,
                   gaps=source.gaps,
                   fromCloud=source.fromCloud
    WHEN NOT MATCHED THEN
        INSERT (time,consumed,produced,consumed_daily_sum,produced_daily_sum,gaps,fromCloud)
        VALUES (source.time,source.consumed,source.produced,source.consumed_daily_sum,source.produced_daily_sum,source.gaps,source.fromCloud);", con))
                    {
                        cmd.Parameters.Add("@time", SqlDbType.BigInt).SqlValue = t;
                        cmd.Parameters.Add("@consumed", SqlDbType.Float).SqlValue = consumed;
                        cmd.Parameters.Add("@produced", SqlDbType.Float).SqlValue = produced;
                        cmd.Parameters.Add("@consumed_daily_sum", SqlDbType.Float).SqlValue = consumed_sum;
                        cmd.Parameters.Add("@produced_daily_sum", SqlDbType.Float).SqlValue = produced_sum;
                        cmd.Parameters.Add("@gaps", SqlDbType.Int).SqlValue = gaps;
                        cmd.Parameters.Add("@fromCloud", SqlDbType.Bit).SqlValue = fromCloud;

                        cmd.ExecuteNonQuery();
                    }
                    con.Close();
                }
            }
            catch (Exception ex)
            {
                // Just log and ignore the error.
                Trace.TraceError(ex.ToString());
            }

        }
    }
}
