import type {
  AnyAnswer,
  AnyQuestion,
  QuestionOption,
} from "@morwalpizvideo/models";
import { AnswerType, QuestionType } from "@morwalpizvideo/models";

export interface CustomFormQuestionsProps {
  questions: AnyQuestion[];
  answers: Record<string, AnyAnswer>;
  onAnswerChange: (question: AnyQuestion, answer: AnyAnswer) => void;
  disabled?: boolean;
}

export function emptyFormAnswer(question: AnyQuestion): AnyAnswer {
  switch (question.questionType) {
    case QuestionType.Open:
    case QuestionType.TextInput:
    case QuestionType.Number:
      return {
        _t: "OpenAnswer",
        questionId: question.questionId,
        answerType: AnswerType.Open,
        textResponse: "",
      };
    case QuestionType.MultipleChoice:
      return {
        _t: "MultipleChoiceAnswer",
        questionId: question.questionId,
        answerType: AnswerType.MultipleChoice,
        selectedOptionIds: [],
      };
    case QuestionType.SingleChoice:
      return {
        _t: "SingleChoiceAnswer",
        questionId: question.questionId,
        answerType: AnswerType.SingleChoice,
        selectedOptionId: "",
      };
    case QuestionType.Boolean:
      return {
        _t: "BooleanAnswer",
        questionId: question.questionId,
        answerType: AnswerType.Boolean,
        value: false,
      };
    case QuestionType.Email:
      return {
        _t: "EmailAnswer",
        questionId: question.questionId,
        answerType: AnswerType.Email,
        email: "",
      };
  }
}

export function CustomFormQuestions({
  questions,
  answers,
  onAnswerChange,
  disabled = false,
}: CustomFormQuestionsProps) {
  return questions
    .slice()
    .sort((left, right) => left.order - right.order)
    .map((question) => {
      const answer = answers[question.questionId] ?? emptyFormAnswer(question);
      return (
        <fieldset key={question.questionId} className="mb-4">
          <legend className="h5">
            {question.questionText}
            {question.isRequired && <span className="text-danger"> *</span>}
          </legend>
          {(question.questionType === QuestionType.Open ||
            question.questionType === QuestionType.TextInput ||
            question.questionType === QuestionType.Number) &&
            (question.questionType === QuestionType.Open ? (
              <textarea
                className="form-control"
                rows={7}
                value={
                  answer.answerType === AnswerType.Open
                    ? answer.textResponse
                    : ""
                }
                disabled={disabled}
                onChange={(event) =>
                  onAnswerChange(question, {
                    _t: "OpenAnswer",
                    questionId: question.questionId,
                    answerType: AnswerType.Open,
                    textResponse: event.target.value,
                  })
                }
              />
            ) : (
              <input
                className="form-control"
                type={question.questionType === QuestionType.Number ? "number" : "text"}
                step={question.questionType === QuestionType.Number ? "any" : undefined}
                aria-label={question.questionText}
                value={
                  answer.answerType === AnswerType.Open
                    ? answer.textResponse
                    : ""
                }
                disabled={disabled}
                onChange={(event) =>
                  onAnswerChange(question, {
                    _t: "OpenAnswer",
                    questionId: question.questionId,
                    answerType: AnswerType.Open,
                    textResponse: event.target.value,
                  })
                }
              />
            ))}
          {(question.questionType === QuestionType.SingleChoice ||
            question.questionType === QuestionType.MultipleChoice) &&
            question.options.map((option: QuestionOption) => {
              const checked =
                question.questionType === QuestionType.SingleChoice
                  ? answer.answerType === AnswerType.SingleChoice &&
                    answer.selectedOptionId === option.optionId
                  : answer.answerType === AnswerType.MultipleChoice &&
                    answer.selectedOptionIds.includes(option.optionId);
              return (
                <label
                  key={option.optionId}
                  className="d-block form-check mb-2"
                >
                  <input
                    className="form-check-input"
                    type={
                      question.questionType === QuestionType.SingleChoice
                        ? "radio"
                        : "checkbox"
                    }
                    name={question.questionId}
                    checked={checked}
                    disabled={disabled}
                    onChange={(event) => {
                      if (question.questionType === QuestionType.SingleChoice) {
                        onAnswerChange(question, {
                          _t: "SingleChoiceAnswer",
                          questionId: question.questionId,
                          answerType: AnswerType.SingleChoice,
                          selectedOptionId: option.optionId,
                        });
                      } else {
                        const selected =
                          answer.answerType === AnswerType.MultipleChoice
                            ? answer.selectedOptionIds
                            : [];
                        onAnswerChange(question, {
                          _t: "MultipleChoiceAnswer",
                          questionId: question.questionId,
                          answerType: AnswerType.MultipleChoice,
                          selectedOptionIds: event.target.checked
                            ? [...selected, option.optionId]
                            : selected.filter(
                                (id: string) => id !== option.optionId,
                              ),
                        });
                      }
                    }}
                  />{" "}
                  {option.optionText}
                </label>
              );
            })}
          {question.questionType === QuestionType.Boolean && (
            <label className="form-check">
              <input
                className="form-check-input"
                type="checkbox"
                checked={
                  answer.answerType === AnswerType.Boolean && answer.value
                }
                disabled={disabled}
                onChange={(event) =>
                  onAnswerChange(question, {
                    _t: "BooleanAnswer",
                    questionId: question.questionId,
                    answerType: AnswerType.Boolean,
                    value: event.target.checked,
                  })
                }
              />{" "}
              True
            </label>
          )}
          {question.questionType === QuestionType.Email && (
            <input
              className="form-control"
              type="email"
              value={
                answer.answerType === AnswerType.Email ? answer.email : ""
              }
              disabled={disabled}
              onChange={(event) =>
                onAnswerChange(question, {
                  _t: "EmailAnswer",
                  questionId: question.questionId,
                  answerType: AnswerType.Email,
                  email: event.target.value,
                })
              }
            />
          )}
        </fieldset>
      );
    });
}
