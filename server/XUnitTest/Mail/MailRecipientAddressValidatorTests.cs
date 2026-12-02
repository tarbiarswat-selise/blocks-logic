using EmailTemplate = Blocks.Genesis.Entities.Os.EmailTemplate;
using FluentAssertions;
using Mail.DomainService.Entities;
using Mail.DomainService.Mails;
using Mail.DomainService.Services;
using Microsoft.Extensions.Options;
using Moq;

namespace XUnitTest.Mail
{
    /// <summary>
    /// <see cref="EmailValidator"/> refuses a recipient or reply-to that is no e-mail address. Before, it passed (To was
    /// only checked for being present) and <see cref="MailMessageComposer.Compose"/> threw a MimeKit.ParseException in
    /// MailboxAddress.Parse, so SendToAny answered HTTP 500 ("Invalid local-part at offset 0" for "[private]") instead of
    /// a 400 that says what is wrong.
    /// </summary>
    public class MailRecipientAddressValidatorTests
    {
        private static EmailValidator Validator() => new(
            new CommonEmailValidator(Mock.Of<IMailRepository>()),
            Options.Create(new MailAttachmentOptions { ValidateAttachmentsExist = false }));

        private static MailToBeSent Mail(string[] to, string[]? cc = null, string[]? bcc = null, string[]? replyTo = null) => new()
        {
            ItemId = "mail-1",
            Name = "welcome",
            Language = "en",
            To = to,
            Cc = cc ?? [],
            Bcc = bcc ?? [],
            ReplyTo = replyTo ?? [],
            Attachments = [],
            SubjectDataContext = [],
            BodyDataContext = [],
            EmailTemplate = new EmailTemplate { ItemId = "t1", Name = "welcome", Language = "en", TemplateSubject = "Welcome", TemplateBody = "<p>Hello</p>" },
            MailServerConfiguration = new MailServerConfiguration { ItemId = "c1", SenderName = "App", SenderAddress = "no-reply@example.ch" },
        };

        private static async Task<Dictionary<string, string>> ErrorsOf(MailToBeSent mail)
        {
            var result = await Validator().ValidateAsync(mail).ConfigureAwait(false);
            // The same conversion MailService.ProcessMailSent makes: it throws on a duplicate key.
            return result.Errors.ToDictionary(e => e.PropertyName, e => e.ErrorMessage);
        }

        [Theory]
        [InlineData("anna.muster@example.ch")]
        [InlineData("Anna Muster <anna.muster@example.ch>")]
        [InlineData("41791234567@sms.example.ch")]
        public async Task An_address_MimeKit_can_put_on_the_message_is_valid(string address)
        {
            (await ErrorsOf(Mail([address], cc: [address], bcc: [address], replyTo: [address]))).Should().BeEmpty();
        }

        [Theory]
        [InlineData("[private]")]
        [InlineData("(comment-only)")]
        [InlineData("@example.ch")]
        [InlineData("a@b@c")]
        public async Task A_recipient_that_is_no_address_is_refused_not_thrown(string address)
        {
            (await ErrorsOf(Mail([address]))).Should().BeEquivalentTo(new Dictionary<string, string>
            {
                ["To"] = "One or more To recipients are not e-mail addresses",
            });
            (await ErrorsOf(Mail(["anna.muster@example.ch"], cc: [address], bcc: [address], replyTo: [address]))).Should().BeEquivalentTo(new Dictionary<string, string>
            {
                ["Cc"] = "One or more Cc recipients are not e-mail addresses",
                ["Bcc"] = "One or more Bcc recipients are not e-mail addresses",
                ["ReplyTo"] = "One or more ReplyTo addresses are not e-mail addresses",
            });
        }

        [Fact]
        public async Task A_blank_entry_keeps_its_own_message_and_one_error_per_list()
        {
            (await ErrorsOf(Mail(["anna.muster@example.ch"], cc: [" "], replyTo: [""]))).Should().BeEquivalentTo(new Dictionary<string, string>
            {
                ["Cc"] = "Empty item found in Cc",
                ["ReplyTo"] = "Empty item found in ReplyTo",
            });
        }

        [Fact]
        public void The_composer_accepts_every_list_the_validator_lets_through()
        {
            var mail = Mail(["Anna Muster <anna.muster@example.ch>"], cc: ["b@example.ch"], bcc: ["c@example.ch"], replyTo: ["d@example.ch"]);
            var message = MailMessageComposer.Compose(mail, new MailBody { Subject = "Welcome", Body = "<p>Hello</p>", Attachments = [] });
            message.To.Mailboxes.Single().Address.Should().Be("anna.muster@example.ch");
        }
    }
}
