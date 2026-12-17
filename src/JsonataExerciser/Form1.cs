using CsvHelper;
using Jsonata.Net.Native;
using Jsonata.Net.Native.Json;
using Jsonata.Net.Native.JsonNet;
using Jsonata.Net.Native.SystemTextJson;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace JsonataExerciser
{
    public sealed partial class Form1 : Form
    {
        private readonly System.Text.Json.JsonSerializerOptions m_stJsonSerializerOptions = new System.Text.Json.JsonSerializerOptions() {
            WriteIndented = true
        };

        private JToken? m_datasetJson = null;
        private JObject? m_bindingsJson = null;
        private JsonataQuery? m_query = null;
        private bool m_ignoreTextChanges = false;
        private OutputProcessingMode m_outputProcessingMode = OutputProcessingMode.Default;
        private readonly CsvWriterOptions m_csvWriterOptionsInvariant = new CsvWriterOptions();
        private readonly CsvWriterOptions m_csvWriterOptionsLocalCulture = new CsvWriterOptions {
            FormatProvider = CultureInfo.CurrentCulture,
            Separator = ';'
        };

        public Form1()
        {
            InitializeComponent();

            sampleComboBox.BeginUpdate();
            foreach (Sample sample in Sample.GetDefaultSamples())
            {
                sampleComboBox.Items.Add(sample);
            }
            ;
            sampleComboBox.EndUpdate();

            outputModeComboBox.BeginUpdate();
            outputModeComboBox.Items.Add(new OutputProcessingItem(OutputProcessingMode.Default, "Jsonata.Net.Native"));
            outputModeComboBox.Items.Add(new OutputProcessingItem(OutputProcessingMode.Newtonsoft, "Json.Net (Newtonsoft.Json)"));
            outputModeComboBox.Items.Add(new OutputProcessingItem(OutputProcessingMode.SystemTextJson, "System.Text.Json"));
            outputModeComboBox.Items.Add(new OutputProcessingItem(OutputProcessingMode.CsvInvariantCulture, "CSV (invariant culture)"));
            outputModeComboBox.Items.Add(new OutputProcessingItem(OutputProcessingMode.CsvCurrentCulture, "CSV (current culture)"));
            outputModeComboBox.SelectedIndex = 0;
            outputModeComboBox.EndUpdate();

            TryParseDataset();
            TryParseBindings();
            TryParseQuery();
        }

        private void DatasetFctb_TextChangedDelayed(object sender, FastColoredTextBoxNS.TextChangedEventArgs e)
        {
            if (!this.m_ignoreTextChanges)
            {
                TryParseDataset();
            }
        }

        private void QueryFctb_TextChangedDelayed(object sender, FastColoredTextBoxNS.TextChangedEventArgs e)
        {
            if (!this.m_ignoreTextChanges)
            {
                TryParseQuery();
            }
        }

        private void BindingsFctb_TextChangedDelayed(object sender, FastColoredTextBoxNS.TextChangedEventArgs e)
        {
            if (!this.m_ignoreTextChanges)
            {
                TryParseBindings();
            }
        }

        private void formatDatasetJsonButton_Click(object sender, EventArgs e)
        {
            if (this.m_datasetJson != null)
            {
                try
                {
                    this.m_ignoreTextChanges = true;
                    this.DatasetFctb.Text = this.m_datasetJson.ToIndentedString();
                    this.jsonlButton.Checked = false;
                }
                finally
                {
                    this.m_ignoreTextChanges = false;
                }
            }
        }

        private void TryParseDataset()
        {
            if (!this.jsonlButton.Checked)
            {
                try
                {
                    this.m_datasetJson = JToken.Parse(this.DatasetFctb.Text);
                }
                catch (Exception ex)
                {
                    this.m_datasetJson = null;
                    this.ResultFctb.Text = "Failed to parse input JSON: " + ex.Message;
                    this.ResultFctb.WordWrap = true;
                }
            }
            else
            {
                try
                {
                    this.m_datasetJson = this.ParseJsonl();
                }
                catch (Exception ex)
                {
                    this.m_datasetJson = null;
                    this.ResultFctb.Text = "Failed to parse input as JSONL: " + ex.Message;
                    this.ResultFctb.WordWrap = true;
                }
            }
            TryApplyQuery();
        }

        private JToken? ParseJsonl()
        {
            JArray result = new JArray(this.DatasetFctb.LinesCount);
            for (int lineIndex = 0; lineIndex < this.DatasetFctb.LinesCount; ++lineIndex)
            {
                string line = this.DatasetFctb.Lines[lineIndex];
                if (String.IsNullOrEmpty(line))
                {
                    continue;
                }
                try
                {
                    JToken token = JToken.Parse(line);
                    result.Add(token);
                }
                catch (Exception ex)
                {
                    throw new Exception($"Error on line {lineIndex + 1}: {ex.Message}", ex);
                }
            }
            return result;
        }

        private void TryParseBindings()
        {
            try
            {
                JToken token = JToken.Parse(this.BindingsFctb.Text);
                if (token.Type != JTokenType.Object)
                {
                    throw new Exception("bindings should be an Object");
                }
                this.m_bindingsJson = (JObject)token;
            }
            catch (Exception ex)
            {
                this.m_bindingsJson = null;
                this.ResultFctb.Text = "Failed to parse bindings JSON: " + ex.Message;
                this.ResultFctb.WordWrap = true;
            }
            TryApplyQuery();
        }

        private void TryParseQuery()
        {
            try
            {
                this.m_query = new JsonataQuery(this.QueryFctb.Text);
            }
            catch (Exception ex)
            {
                this.m_query = null;
                this.ResultFctb.Text = "Failed to parse query: " + ex.Message;
                this.ResultFctb.WordWrap = true;
            }
            TryApplyQuery();
        }

        private string ConvertToCsv(JToken data, bool invariant)
        {
            JArray array;
            switch (data.Type)
            {
            case JTokenType.Object:
                {
                    array = new JArray();
                    array.Add(data);
                }
                break;
            case JTokenType.Array:
                array = (JArray)data;
                break;
            default:
                return data.ToFlatString();
            }

            IEnumerable<object> records = array.ChildrenTokens.Select(t => t.ToObject<object>());

            using StringWriter writer = new StringWriter();
            using (CsvWriter csv = CsvWriter.Create(writer, options: invariant? this.m_csvWriterOptionsInvariant:this.m_csvWriterOptionsLocalCulture))
            {
                csv.WriteRecords(records);
            }

            string csvString = writer.ToString();
            return csvString;
        }

        private void TryApplyQuery()
        {
            if (this.m_datasetJson == null || this.m_query == null)
            {
                return;
            }

            try
            {
                JToken result = this.m_query.Eval(this.m_datasetJson, bindings: this.m_bindingsJson);
                string resultText;
                switch (this.m_outputProcessingMode)
                {
                case OutputProcessingMode.Default:
                    resultText = result.ToIndentedString();
                    break;
                case OutputProcessingMode.Newtonsoft:
                    {
                        Newtonsoft.Json.Linq.JToken newtonsoft = result.ToNewtonsoft();
                        resultText = Newtonsoft.Json.JsonConvert.SerializeObject(newtonsoft, Newtonsoft.Json.Formatting.Indented);
                    }
                    break;
                case OutputProcessingMode.SystemTextJson:
                    {
                        System.Text.Json.Nodes.JsonNode? stJson = result.ToSystemTextJsonNode();
                        if (stJson == null)
                        {
                            resultText = "null";
                        }
                        else if (stJson.GetValueKind() == System.Text.Json.JsonValueKind.Undefined)
                        {
                            resultText = "undefined";   //calling any other method would cause InvalidOperationException
                        }
                        else
                        {
                            resultText = stJson.ToJsonString(this.m_stJsonSerializerOptions);
                        }
                    }
                    break;
                case OutputProcessingMode.CsvInvariantCulture:
                    resultText = this.ConvertToCsv(result, invariant:true);
                    break;
                case OutputProcessingMode.CsvCurrentCulture:
                    resultText = this.ConvertToCsv(result, invariant: false);
                    break;
                default:
                    throw new NotSupportedException("Should not happen: " + this.m_outputProcessingMode);
                }
                this.ResultFctb.WordWrap = false;
                this.ResultFctb.Text = resultText;
            }
            catch (Exception ex)
            {
                this.ResultFctb.Text = "Failed to execute query: " + ex.Message;
                this.ResultFctb.WordWrap = true;
            }
        }

        private void sampleComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            Sample? sample = (Sample?)this.sampleComboBox.SelectedItem;
            if (sample != null)
            {
                try
                {
                    this.m_ignoreTextChanges = true;
                    this.m_datasetJson = null;
                    this.m_bindingsJson = null;
                    this.m_query = null;

                    this.DatasetFctb.Text = sample.data;
                    this.BindingsFctb.Text = sample.bindings;
                    this.QueryFctb.Text = sample.query;

                    TryParseDataset();
                    TryParseBindings();
                    TryParseQuery();
                }
                finally
                {
                    this.m_ignoreTextChanges = false;
                }
            }
        }

        private void outputModeComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            OutputProcessingItem? item = (OutputProcessingItem?)this.outputModeComboBox.SelectedItem;
            if (item != null)
            {
                this.m_outputProcessingMode = item.mode;
                this.TryApplyQuery();
            }
        }

        private enum OutputProcessingMode
        {
            Default,
            Newtonsoft,
            SystemTextJson,
            CsvInvariantCulture,
            CsvCurrentCulture
        }

        private sealed class OutputProcessingItem
        {
            internal readonly OutputProcessingMode mode;
            private readonly string m_name;

            internal OutputProcessingItem(OutputProcessingMode mode, string name)
            {
                this.mode = mode;
                this.m_name = name;
            }

            public override string ToString()
            {
                return this.m_name;
            }
        }

        private void jsonlButton_CheckStateChanged(object sender, EventArgs e)
        {
            if (!this.m_ignoreTextChanges)
            {
                TryParseDataset();
            }
        }
    }
}
