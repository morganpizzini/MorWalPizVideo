using MongoDB.Bson.Serialization.Attributes;
using System.Runtime.Serialization;
using System.Text.Json.Serialization;

namespace MorWalPizVideo.Server.Models
{
    /// <summary>
    /// Base class for all custom form questions
    /// </summary>
    [BsonIgnoreExtraElements]
    [DataContract]
    [BsonDiscriminator(RootClass = true)]
    [BsonKnownTypes(typeof(OpenQuestion), typeof(TextInputQuestion), typeof(NumberQuestion), typeof(MultipleChoiceQuestion), typeof(SingleChoiceQuestion), typeof(BooleanQuestion), typeof(EmailQuestion))]
    public abstract record CustomFormQuestion
    {
        protected CustomFormQuestion(string questionId, string questionText, QuestionType questionType, bool isRequired, int order)
        {
            QuestionId = questionId;
            QuestionText = questionText;
            QuestionType = questionType;
            IsRequired = isRequired;
            Order = order;
        }

        /// <summary>
        /// Unique identifier for this question
        /// </summary>
        [DataMember]
        [BsonElement("questionId")]
        public string QuestionId { get; init; }

        /// <summary>
        /// The question text to display
        /// </summary>
        [DataMember]
        [BsonElement("questionText")]
        public string QuestionText { get; init; }

        /// <summary>
        /// Type of question (OpenText, MultipleChoice, SingleChoice)
        /// </summary>
        [DataMember]
        [BsonElement("questionType")]
        public QuestionType QuestionType { get; init; }

        /// <summary>
        /// Whether this question must be answered
        /// </summary>
        [DataMember]
        [BsonElement("isRequired")]
        public bool IsRequired { get; init; }

        /// <summary>
        /// Display order of the question in the form
        /// </summary>
        [DataMember]
        [BsonElement("order")]
        public int Order { get; init; }
    }

    /// <summary>
    /// Open text question allowing free-form text responses
    /// </summary>
    [BsonIgnoreExtraElements]
    [DataContract]
    [BsonDiscriminator("OpenQuestion")]
    public record OpenQuestion : CustomFormQuestion
    {
        [JsonConstructor]
        public OpenQuestion(string questionId, string questionText, bool isRequired, int order)
            : base(questionId, questionText, QuestionType.OpenText, isRequired, order)
        {
        }

    }

    [BsonIgnoreExtraElements]
    [DataContract]
    [BsonDiscriminator("TextInputQuestion")]
    public record TextInputQuestion : CustomFormQuestion
    {
        [JsonConstructor]
        public TextInputQuestion(string questionId, string questionText, bool isRequired, int order)
            : base(questionId, questionText, QuestionType.TextInput, isRequired, order)
        {
        }
    }

    [BsonIgnoreExtraElements]
    [DataContract]
    [BsonDiscriminator("NumberQuestion")]
    public record NumberQuestion : CustomFormQuestion
    {
        [JsonConstructor]
        public NumberQuestion(string questionId, string questionText, bool isRequired, int order)
            : base(questionId, questionText, QuestionType.Number, isRequired, order)
        {
        }
    }

    /// <summary>
    /// Multiple choice question allowing multiple selections (checkboxes)
    /// </summary>
    [BsonIgnoreExtraElements]
    [DataContract]
    [BsonDiscriminator("MultipleChoiceQuestion")]
    public record MultipleChoiceQuestion : CustomFormQuestion
    {
        private QuestionOption[] _options = Array.Empty<QuestionOption>();

        [JsonConstructor]
        public MultipleChoiceQuestion(string questionId, string questionText, bool isRequired, int order, QuestionOption[] options)
            : base(questionId, questionText, QuestionType.MultipleChoice, isRequired, order)
        {
            Options = options ?? Array.Empty<QuestionOption>();
        }

        /// <summary>
        /// Available options for this multiple choice question
        /// </summary>
        [DataMember]
        [BsonElement("options")]
        public QuestionOption[] Options
        {
            get => _options ?? Array.Empty<QuestionOption>();
            init => _options = value ?? Array.Empty<QuestionOption>();
        }
    }

    /// <summary>
    /// Single choice question allowing one selection only (radio buttons)
    /// </summary>
    [BsonIgnoreExtraElements]
    [DataContract]
    [BsonDiscriminator("SingleChoiceQuestion")]
    public record SingleChoiceQuestion : CustomFormQuestion
    {
        private QuestionOption[] _options = Array.Empty<QuestionOption>();

        [JsonConstructor]
        public SingleChoiceQuestion(string questionId, string questionText, bool isRequired, int order, QuestionOption[] options)
            : base(questionId, questionText, QuestionType.SingleChoice, isRequired, order)
        {
            Options = options ?? Array.Empty<QuestionOption>();
        }

        /// <summary>
        /// Available options for this single choice question
        /// </summary>
        [DataMember]
        [BsonElement("options")]
        public QuestionOption[] Options
        {
            get => _options ?? Array.Empty<QuestionOption>();
            init => _options = value ?? Array.Empty<QuestionOption>();
        }
    }

    [BsonIgnoreExtraElements]
    [DataContract]
    [BsonDiscriminator("BooleanQuestion")]
    public record BooleanQuestion : CustomFormQuestion
    {
        [JsonConstructor]
        public BooleanQuestion(string questionId, string questionText, bool isRequired, int order)
            : base(questionId, questionText, QuestionType.Boolean, isRequired, order)
        {
        }
    }

    [BsonIgnoreExtraElements]
    [DataContract]
    [BsonDiscriminator("EmailQuestion")]
    public record EmailQuestion : CustomFormQuestion
    {
        [JsonConstructor]
        public EmailQuestion(string questionId, string questionText, bool isRequired, int order)
            : base(questionId, questionText, QuestionType.Email, isRequired, order)
        {
        }
    }
}
