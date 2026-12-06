using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Azure.Messaging.ServiceBus.Administration;
using PurpleExplorer.Models;
using AzureMessage = Azure.Messaging.ServiceBus.ServiceBusMessage;

namespace PurpleExplorer.Helpers.Demo;

/// <summary>
///     Sends calls for the <see cref="DemoServiceBus.DefaultConnectionString" /> connection to the demo helper,
///     and every other connection to Azure.
/// </summary>
public class DemoAwareTopicHelper(ITopicHelper azureHelper, ITopicHelper demoHelper) : ITopicHelper
{
    public Task<NamespaceProperties> GetNamespaceInfo(ServiceBusConnectionString connectionString) =>
        For(connectionString).GetNamespaceInfo(connectionString);

    public Task<IList<ServiceBusTopic>> GetTopicsAndSubscriptions(ServiceBusConnectionString connectionString) =>
        For(connectionString).GetTopicsAndSubscriptions(connectionString);

    public Task<ServiceBusTopic> GetTopic(
        ServiceBusConnectionString connectionString,
        string topicPath,
        bool retrieveSubscriptions) =>
        For(connectionString).GetTopic(connectionString, topicPath, retrieveSubscriptions);

    public Task<ServiceBusSubscription> GetSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName) =>
        For(connectionString).GetSubscription(connectionString, topicPath, subscriptionName);

    public Task CreateSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName) =>
        For(connectionString).CreateSubscription(connectionString, topicPath, subscriptionName);

    public Task DeleteSubscription(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionName) =>
        For(connectionString).DeleteSubscription(connectionString, topicPath, subscriptionName);

    public Task<IList<Message>> GetDlqMessages(
        ServiceBusConnectionString connectionString,
        string topic,
        string subscription) =>
        For(connectionString).GetDlqMessages(connectionString, topic, subscription);

    public Task<IList<Message>> GetMessagesBySubscription(
        ServiceBusConnectionString connectionString,
        string topicName,
        string subscriptionName) =>
        For(connectionString).GetMessagesBySubscription(connectionString, topicName, subscriptionName);

    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, string content) =>
        For(connectionString).SendMessage(connectionString, topicPath, content);

    public Task SendMessage(ServiceBusConnectionString connectionString, string topicPath, AzureMessage message) =>
        For(connectionString).SendMessage(connectionString, topicPath, message);

    public Task DeleteMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        Message message,
        bool isDlq) =>
        For(connectionString).DeleteMessage(connectionString, topicPath, subscriptionPath, message, isDlq);

    public Task<long> PurgeMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        bool isDlq) =>
        For(connectionString).PurgeMessages(connectionString, topicPath, subscriptionPath, isDlq);

    public Task PurgeSelectedMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        bool isDlq,
        IEnumerable<long> sequenceNumbers,
        Action<long> onMessagePurged) =>
        For(connectionString)
            .PurgeSelectedMessages(
                connectionString,
                topicPath,
                subscriptionPath,
                isDlq,
                sequenceNumbers,
                onMessagePurged);

    public Task<long> TransferDlqMessages(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath) =>
        For(connectionString).TransferDlqMessages(connectionString, topicPath, subscriptionPath);

    public Task ResubmitDlqMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        Message message) =>
        For(connectionString).ResubmitDlqMessage(connectionString, topicPath, subscriptionPath, message);

    public Task DeadLetterMessage(
        ServiceBusConnectionString connectionString,
        string topicPath,
        string subscriptionPath,
        Message message) =>
        For(connectionString).DeadLetterMessage(connectionString, topicPath, subscriptionPath, message);

    private ITopicHelper For(ServiceBusConnectionString connectionString) =>
        DemoServiceBus.IsDemoConnectionString(connectionString) ? demoHelper : azureHelper;
}
