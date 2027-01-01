// Copyright (c) Cingulara LLC 2025 and Tutela LLC 2025. All rights reserved.
// Licensed under the GNU GENERAL PUBLIC LICENSE Version 3, 29 June 2007 license. See LICENSE file in the project root for full license information.
using System;
using System.Collections.Generic;
using NATS.Client.Core;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using NLog.Config;
using openrmf_msg_controls.Models;
using openrmf_msg_controls.Classes;
using openrmf_msg_controls.Database;
using Newtonsoft.Json;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

namespace openrmf_msg_controls
{
    class Program
    {

        /// <summary>
        /// Finds the first index or integer of the NIST family of controls from the 
        /// text you passed in
        /// </summary>
        /// <param name="term">The full index you are looking to parse.</param>
        /// <returns>An integer showing the main family for the NIST control</returns>
        private static int GetFirstIndex(string term) {
            int space = term.IndexOf(" ");
            int period = term.IndexOf(".");
            if (space < 0 && period < 0)
                return -1;
            else if (space > 0 && period > 0 && space < period ) // see which we hit first
                return space;
            else if (space > 0 && period > 0 && space > period )
                return period;
            else if (space > 0) 
                return space;
            else 
                return period;
        }

        private static string GetMessageData(NatsMsg<byte[]> message)
        {
            return Encoding.UTF8.GetString(message.Data ?? Array.Empty<byte>());
        }

        static async Task Main(string[] args)
        {
            // Configure MongoDB GUID serialization for legacy compatibility
            BsonSerializer.RegisterSerializer(new GuidSerializer(GuidRepresentation.CSharpLegacy));
            
            LogManager.Configuration = new XmlLoggingConfiguration($"{AppContext.BaseDirectory}nlog.config");

            var logger = LogManager.GetLogger("openrmf_msg_controls");
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOGLEVEL"))) // default
                LogManager.Configuration.Variables["logLevel"] = "Warn";
            else if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LOGLEVEL"))) {
                switch (Environment.GetEnvironmentVariable("LOGLEVEL"))
                {
                    case "5":
                        LogManager.Configuration.Variables["logLevel"] = "Critical";
                        break;
                    case "4":
                        LogManager.Configuration.Variables["logLevel"] = "Error";
                        break;
                    case "3":
                        LogManager.Configuration.Variables["logLevel"] = "Warn";
                        break;
                    case "2":
                        LogManager.Configuration.Variables["logLevel"] = "Info";
                        break;
                    case "1":
                        LogManager.Configuration.Variables["logLevel"] = "Debug";
                        break;
                    case "0":
                        LogManager.Configuration.Variables["logLevel"] = "Trace";
                        break;
                    default:
                        LogManager.Configuration.Variables["logLevel"] = "Warn";
                        break;
                }
            }
            LogManager.ReconfigExistingLoggers();
            await using var client = RecordGenerator.GetNATSClient();
            await client.ConnectAsync();

            var options = new DbContextOptionsBuilder<ControlsDBContext>().UseInMemoryDatabase("ControlSet").Options;
            using var _context = new ControlsDBContext(options);
            using var contextLock = new SemaphoreSlim(1, 1);

            // setup the internal database
            ControlsLoader.LoadControlsXML(_context);

            // send back a full listing of controls based on the filter passed in
            async Task GetControls(NatsMsg<byte[]> message)
            {
                string data = GetMessageData(message);
                try {
                    // print the message
                    logger.Info("New NATS subject: {0}", message.Subject);
                    logger.Info("New NATS data: {0}", data);
                    var listing = _context.ControlSets.ToList();
                    var result = new List<ControlSet>(); // put all results in here
                    Filter filter = JsonConvert.DeserializeObject<Filter>(data);
                    if (listing != null) {
                        // figure out the impact level filter
                        if (filter != null && !string.IsNullOrEmpty(filter.impactLevel) && filter.impactLevel.Trim().ToLower() == "low")
                            result = listing.Where(x => x.lowimpact).ToList();
                        else if (filter != null && !string.IsNullOrEmpty(filter.impactLevel) && filter.impactLevel.Trim().ToLower() == "moderate")
                            result = listing.Where(x => x.moderateimpact).ToList();
                        else if (filter != null && !string.IsNullOrEmpty(filter.impactLevel) && filter.impactLevel.Trim().ToLower() == "high")
                            result = listing.Where(x => x.highimpact).ToList();
                        else
                            result = listing; // get all the data

                        // include things that are not P0 meaning not used, and that there is no low/moderate/high designation
                        // these should always be included where the combination of all "false" and not P0 = include them
                        result.AddRange(listing.Where(x => x.priority != "P0" && x.family.ToLower() != "pii" && 
                            !x.lowimpact && !x.moderateimpact && !x.highimpact ).ToList());

                        // see if the PII  filter is true, and if so add in the PII family by appending that to the result from above
                        if (filter.pii) {
                            result.AddRange(listing.Where(x => !string.IsNullOrEmpty(x.family) && x.family.ToLower() == "pii").ToList());
                        }
                    }
                    // now publish it back out w/ the reply subject
                    string msg = JsonConvert.SerializeObject(result);
                    // publish back out on the reply line to the calling publisher
                    logger.Info("Sending back compressed Checklist Data");
                    await message.ReplyAsync(Encoding.UTF8.GetBytes(Compression.CompressString(msg)));
                }
                catch (Exception ex) {
                    // log it here
                    logger.Error(ex, "Error retrieving controls for the filter sent {0}", data);
                }
            }
            
            // send back a full listing of controls based on the filter passed in
            async Task GetControlsByTerm(NatsMsg<byte[]> message)
            {
                string data = GetMessageData(message);
                try {
                    // print the message
                    logger.Info("New NATS subject: {0}", message.Subject);
                    logger.Info("New NATS data: {0}", data);
                    string term = data;
                    string searchTerm = term.Replace(" ", ""); // get rid of things we do not need
                    string msg = "";
                    // find the control from the data passed in
                    var result = _context.ControlSets.Where(x => x.subControlNumber == searchTerm || x.number == searchTerm).ToList();
                    if (result != null && result.Count > 0)
                        msg = JsonConvert.SerializeObject(result.FirstOrDefault());
                    else { // try to get the main family description and return that
                        int index = GetFirstIndex(term);
                        if (index < 0)
                            msg = "";
                        else { // see if there is a family title we can pass back
                            searchTerm = term.Substring(0, index).Trim();
                            result = _context.ControlSets.Where(x => x.subControlNumber == searchTerm || x.number == searchTerm).ToList();
                            if (result != null && result.Count > 0)
                                msg = JsonConvert.SerializeObject(result.FirstOrDefault());
                            else
                                msg = "";
                        }
                    }

                    // publish back out on the reply line to the calling publisher
                    logger.Info("Sending back compressed Checklist Data");
                    await message.ReplyAsync(Encoding.UTF8.GetBytes(Compression.CompressString(msg)));
                }
                catch (Exception ex) {
                    // log it here
                    logger.Error(ex, "Error retrieving control for search term {0}", data);
                }
            }

            logger.Info("setting up the OpenRMF control subscription by filter");
            await using var controls = await client.Connection.SubscribeCoreAsync<byte[]>("openrmf.controls");

            logger.Info("setting up the OpenRMF control subscription by search term");
            await using var controlsByTerm = await client.Connection.SubscribeCoreAsync<byte[]>("openrmf.controls.search");

            using var cancellation = new CancellationTokenSource();
            ConsoleCancelEventHandler cancelHandler = (sender, eventArgs) =>
            {
                eventArgs.Cancel = true;
                cancellation.Cancel();
            };
            Console.CancelKeyPress += cancelHandler;
            try
            {
                await Task.WhenAll(
                    ProcessMessagesAsync(controls, GetControls, contextLock, logger, cancellation),
                    ProcessMessagesAsync(controlsByTerm, GetControlsByTerm, contextLock, logger, cancellation));
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
            finally
            {
                Console.CancelKeyPress -= cancelHandler;
            }
        }

        private static async Task ProcessMessagesAsync(
            INatsSub<byte[]> subscription,
            Func<NatsMsg<byte[]>, Task> handler,
            SemaphoreSlim contextLock,
            Logger logger,
            CancellationTokenSource cancellation)
        {
            try
            {
                await foreach (var message in subscription.Msgs.ReadAllAsync(cancellation.Token))
                {
                    if (message.Error != null)
                    {
                        logger.Error(message.Error, "Error reading NATS message on {0}", message.Subject);
                        continue;
                    }

                    await contextLock.WaitAsync(cancellation.Token);
                    try
                    {
                        await handler(message);
                    }
                    finally
                    {
                        contextLock.Release();
                    }
                }

                if (!cancellation.IsCancellationRequested)
                    throw new InvalidOperationException("NATS subscription ended unexpectedly.");
            }
            finally
            {
                cancellation.Cancel();
            }
        }
    }
}
