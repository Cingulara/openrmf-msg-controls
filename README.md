![.NET Core Build and Test](https://github.com/Cingulara/openrmf-msg-controls/workflows/.NET%20Core%20Build%20and%20Test/badge.svg)

# openrmf-msg-controls
Messaging service to respond to internal API requests to receive a list of controls. This is all using a NATS Request/Reply scenario. This uses 
an XML file to load an internal memory database of sorts to query and receive data from. Update the database = update the 
XML file and redeploy.

* openrmf.controls
* openrmf.controls.search

Set `NATSSERVERURL` to the NATS server URL; if unset, the client uses its default URL.
Requests use UTF-8 payloads, and replies retain the existing UTF-8, Base64-encoded
compressed format.

## What is required
* .NET 10.x
* running `dotnet add package NATS.Net` to add the package
* dotnet restore to pull in all required libraries
* The C# NATS.Net library 

## Running the NATS docker images
* docker run --rm --name nats-main -p 4222:4222 -p 6222:6222 -p 8222:8222 nats:2.15.4-alpine3.25
* this is the default and lets you run a NATS server version 2.x (as of 12/2026)
* just runs in memory and no streaming (that is separate)

## What is required
* .NET 10.x
* `dotnet restore` to pull in the required libraries, including NATS.Net 3.3.1
* `dotnet test tests/openrmf-msg-controls-tests.csproj` to run the tests

## Making your local Docker image
* make docker
* make dockerhub