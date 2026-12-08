Feature: DayOverview

Feature test for the AI day overview endpoint.

@day-overview @api
Scenario: Overview of a light day
	Given We have user 'Nora' with claims 'ReadWrite'
	When We are connecting as 'Nora'
	And We create 3 incremental tasks tagged 'Nora'
	When We request the day overview
	Then The response should be 200 OK
	And The overview should contain the LLM summary
	And The overview should not flag a busy day
	And The response should report 3 open tasks
	And The LLM should have received exactly 3 todo items
	And The LLM should have received the 3 oldest tasks of 'Nora'

@day-overview @api
Scenario: Overview of a busy day uses only the 5 oldest tasks
	Given We have user 'Oscar' with claims 'ReadWrite'
	When We are connecting as 'Oscar'
	And We create 7 incremental tasks tagged 'Oscar'
	When We request the day overview
	Then The response should be 200 OK
	And The overview should flag a busy day
	And The response should report 7 open tasks
	And The LLM should have received exactly 5 todo items
	And The LLM should have received the 5 oldest tasks of 'Oscar'
	And The LLM should not have received task 'Oscar - 7'

@day-overview @api
Scenario: Day overview is partitioned per user
	Given We have user 'Frank' with claims 'ReadWrite'
	And We have user 'Gina' with claims 'ReadWrite'
	When We are connecting as 'Frank'
	And We create 3 incremental tasks tagged 'Frank'
	When We are connecting as 'Gina'
	And We create 3 incremental tasks tagged 'Gina'
	When We are connecting as 'Frank'
	And We request the day overview
	Then The response should be 200 OK
	And The response should report 3 open tasks
	And The LLM should have received exactly 3 todo items
	And The LLM should not have received task 'Gina - 1'
	When We are connecting as 'Gina'
	And We request the day overview
	Then The response should be 200 OK
	And The response should report 3 open tasks
	And The LLM should have received exactly 3 todo items
	And The LLM should not have received task 'Frank - 1'

@day-overview @api
Scenario: Anonymous access is rejected
	When We are connecting anonymously
	And We request the day overview
	Then The response should be 401 Unauthorized
